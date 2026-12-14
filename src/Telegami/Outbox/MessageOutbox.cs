using System.Diagnostics;
using System.Threading.Channels;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;

namespace Telegami.Outbox;

internal sealed class MessageOutbox(IMessageOutboxStore store, OutboxOptions options, ITelegramBotClient client) : IMessageOutbox
{
    private readonly record struct Notice(long ChatId, DateTimeOffset? FinishedAt = null);
    private sealed class CompletionWaiters
    {
        public readonly TaskCompletionSource<OutboxStatus> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Count;
    }
    private readonly Channel<Notice> _events = Channel.CreateUnbounded<Notice>(new() { SingleReader = true });
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private readonly object _admission = new();
    private readonly HashSet<long> _notifications = [];
    private readonly Dictionary<Guid, CompletionWaiters> _waiters = [];
    private readonly Dictionary<Guid, TaskCompletionSource<OutboxSendResult>> _resultWaiters = [];
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _activeCalls;
    private bool _closed;
    private Task _worker = Task.CompletedTask;
    private long _pauseTicks;
    private DateTimeOffset _nextSend;

    public async Task<Guid> EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default)
    {
        lock (_admission)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            _activeCalls++;
        }
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
            var id = Guid.NewGuid();
            await EnqueueCoreAsync(id, message, linked.Token).ConfigureAwait(false);
            return id;
        }
        finally
        {
            lock (_admission) ReleaseCall();
        }
    }

    public async Task<OutboxSendResult> EnqueueAndWaitForResultAsync(OutboxMessage message, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var id = Guid.NewGuid();
        var waiter = new TaskCompletionSource<OutboxSendResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_admission)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            // A worker already servicing this chat can reserve the job as soon as the store publishes it.
            _resultWaiters.Add(id, waiter);
            _activeCalls++;
        }
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
            await EnqueueCoreAsync(id, message, linked.Token).ConfigureAwait(false);
            return await waiter.Task.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_admission)
            {
                _resultWaiters.Remove(id);
                ReleaseCall();
            }
        }
    }

    private async Task EnqueueCoreAsync(Guid id, OutboxMessage message, CancellationToken ct)
    {
        var content = OutboxContent.Snapshot(message);
        using var file = message.FilePath == null ? null : File.OpenRead(message.FilePath);
        await store.EnqueueAsync(id, content, file ?? (message.Attachment as InputFileStream)?.Content, ct)
            .ConfigureAwait(false);
        WakeChat(message.ChatId);
    }

    public Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken cancellationToken = default)
        => store.GetStatusAsync(id, cancellationToken);

    public async Task<OutboxStatus> WaitForCompletionAsync(Guid id, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        CompletionWaiters waiters;
        lock (_admission)
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            if (!_waiters.TryGetValue(id, out waiters!))
                _waiters.Add(id, waiters = new());
            waiters.Count++;
            _activeCalls++;
        }
        try
        {
            // Subscribe before reading so a terminal save during the lookup cannot be missed.
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
            var status = await store.GetStatusAsync(id, linked.Token).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Outbox job '{id}' was not found.");
            if (status.IsTerminal) return status;
            return await waiters.Completion.Task.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (_admission)
            {
                if (--waiters.Count == 0) _waiters.Remove(id);
                ReleaseCall();
            }
        }
    }

    // Called with the admission lock held.
    private void ReleaseCall()
    {
        if (--_activeCalls == 0 && _closed) _drained.TrySetResult();
    }

    private void CompleteWaiters(OutboxStatus status, Message? message = null)
    {
        lock (_admission)
        {
            if (_waiters.TryGetValue(status.Id, out var waiters)) waiters.Completion.TrySetResult(status);
            if (_resultWaiters.TryGetValue(status.Id, out var waiter))
                waiter.TrySetResult(new(status, status.State == OutboxState.Sent ? message : null));
        }
    }

    internal async Task StartAsync()
    {
        var recovery = await store.RecoverAsync(_stop.Token).ConfigureAwait(false);
        foreach (var status in recovery.Interrupted) CompleteWaiters(status);
        ExtendPause(recovery.PausedUntil);
        foreach (var chat in recovery.PendingChats) WakeChat(chat);
        _worker = Task.Run(() => RunAsync(recovery.Interrupted, _stop.Token));
    }

    internal async Task StopAsync()
    {
        lock (_admission)
        {
            _closed = true;
            if (_activeCalls == 0) _drained.TrySetResult();
        }
        await _stop.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(_drained.Task, _worker).ConfigureAwait(false);
        _stop.Dispose();
        _sendGate.Dispose();
    }

    private void WakeChat(long chatId)
    {
        lock (_admission)
            if (_notifications.Add(chatId)) _events.Writer.TryWrite(new(chatId));
    }

    private async Task RunAsync(IReadOnlyCollection<OutboxStatus> interrupted, CancellationToken ct)
    {
        var scheduled = new HashSet<long>();
        var ready = new PriorityQueue<long, (DateTimeOffset Due, long Turn)>();
        var running = new Dictionary<long, Task>();
        long turn = 0;
        try
        {
            foreach (var status in interrupted) await NotifyFailureAsync(status).ConfigureAwait(false);
            while (!ct.IsCancellationRequested)
            {
                // Bound each drain so continuous producers cannot starve the consumer.
                for (var i = 0; i < 256 && _events.Reader.TryRead(out var notice); i++)
                {
                    if (notice.FinishedAt.HasValue)
                    {
                        await running[notice.ChatId].ConfigureAwait(false);
                        running.Remove(notice.ChatId);
                    }
                    else
                    {
                        lock (_admission) _notifications.Remove(notice.ChatId);
                        if (!scheduled.Add(notice.ChatId)) continue;
                    }
                    ready.Enqueue(notice.ChatId, (notice.FinishedAt ?? options.Clock.GetUtcNow(), turn++));
                }

                DateTimeOffset? wakeAt = null;
                if (running.Count < options.MaxParallelSends && ready.TryPeek(out var chat, out var priority))
                {
                    var now = options.Clock.GetUtcNow();
                    wakeAt = Later(priority.Due, PausedUntil);
                    if (wakeAt <= now)
                    {
                        ready.Dequeue();
                        OutboxReservation head;
                        try { head = await store.ReserveAsync(chat, now, ct).ConfigureAwait(false); }
                        catch (Exception ex) when (!ct.IsCancellationRequested)
                        {
                            Trace.TraceError("Outbox reservation failed: {0}", ex);
                            ready.Enqueue(chat, (now.AddSeconds(1), turn++));
                            continue;
                        }
                        if (head.Attempt != null)
                            running.Add(chat, DeliverAsync(head.Attempt, ct));
                        else if (head.RetryAt is { } retryAt)
                            ready.Enqueue(chat, (retryAt, turn++));
                        else
                            scheduled.Remove(chat);
                        continue;
                    }
                }
                await WaitForWorkAsync(wakeAt, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { await Task.WhenAll(running.Values).ConfigureAwait(false); }
    }

    private async Task WaitForWorkAsync(DateTimeOffset? due, CancellationToken ct)
    {
        if (due == null)
        {
            await _events.Reader.WaitToReadAsync(ct).ConfigureAwait(false);
            return;
        }
        var delay = due.Value - options.Clock.GetUtcNow();
        if (delay <= TimeSpan.Zero) return;
        using var timer = new CancellationTokenSource(TimerDelay(delay), options.Clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, ct);
        try { await _events.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (timer.IsCancellationRequested) { }
    }

    private async Task DeliverAsync(OutboxAttempt attempt, CancellationToken ct)
    {
        var status = attempt.Status;
        var chatReady = options.Clock.GetUtcNow();
        DateTimeOffset? pause = null;
        Message? sentMessage = null;
        var issued = false;
        try
        {
            using var upload = attempt.Content.FileName == null ? null :
                await store.OpenAttachmentAsync(status.Id, ct).ConfigureAwait(false);
            Task<Message>? response = null;
            await _sendGate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                await WaitForSendSlotAsync(ct).ConfigureAwait(false);
                status = status with { State = OutboxState.Sending };
                await store.SaveAsync(status, null, ct).ConfigureAwait(false);
                attempt = attempt with { Status = status };
                var start = options.Clock.GetUtcNow();
                if (start < PausedUntil)
                {
                    // A concurrent request received flood control while this reservation was being persisted.
                    status = status with { State = OutboxState.Pending, NextAttemptAt = PausedUntil };
                }
                else
                {
                    issued = true;
                    response = attempt.Content.SendAsync(client, upload, ct);
                    // Measure spacing after handing the request to the client, including synchronous preparation.
                    var dispatchedAt = options.Clock.GetUtcNow();
                    _nextSend = dispatchedAt + Interval(TimeSpan.TicksPerSecond, options.MessagesPerSecond);
                    chatReady = dispatchedAt + ChatInterval(attempt.Content.IsGroup);
                }
            }
            finally { _sendGate.Release(); }
            if (response != null)
            {
                sentMessage = await response.ConfigureAwait(false);
                status = status with { State = OutboxState.Sent, TelegramMessageId = sentMessage.Id,
                    Error = null, TelegramErrorCode = null };
            }
        }
        catch (OperationCanceledException) when (!issued && ct.IsCancellationRequested)
        {
            status = status with { State = OutboxState.Pending };
        }
        catch (Exception ex)
        {
            var now = options.Clock.GetUtcNow();
            var api = ex as ApiRequestException;
            if (api?.ErrorCode == 429)
            {
                pause = now.AddSeconds(Math.Max(1, api.Parameters?.RetryAfter ?? 1));
                ExtendPause(pause);
            }
            try
            {
                var decision = options.RetryPolicy(new(attempt, ex));
                status = status with { State = decision.State, NextAttemptAt = decision.State == OutboxState.Pending
                    ? Later(now + decision.Delay, pause ?? now) : null, Error = ex.Message, TelegramErrorCode = api?.ErrorCode };
            }
            catch (Exception policyError)
            {
                Trace.TraceError("Outbox retry policy failed: {0}", policyError);
                status = status with { State = OutboxState.Unknown, Error = ex.Message, TelegramErrorCode = api?.ErrorCode };
            }
        }
        // A storage error after an accepted send must only retry the receipt write.
        while (true)
        {
            try
            {
                await store.SaveAsync(status, pause, CancellationToken.None).ConfigureAwait(false);
                break;
            }
            catch (Exception ex)
            {
                Trace.TraceError("Outbox could not save result for {0}: {1}", status.Id, ex);
                if (ct.IsCancellationRequested) return;
                try { await Task.Delay(TimeSpan.FromSeconds(1), options.Clock, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            }
        }
        if (status.IsTerminal) CompleteWaiters(status, sentMessage);
        if (status.State is OutboxState.Failed or OutboxState.Unknown)
            await NotifyFailureAsync(status).ConfigureAwait(false);
        _events.Writer.TryWrite(new(status.ChatId, Later(chatReady, status.NextAttemptAt ?? chatReady)));
    }

    private async Task NotifyFailureAsync(OutboxStatus status)
    {
        try
        {
            if (options.OnFailedAsync != null) await options.OnFailedAsync(status).ConfigureAwait(false);
        }
        catch (Exception ex) { Trace.TraceError("Outbox failure handler for {0} threw: {1}", status.Id, ex); }
    }

    private async Task WaitForSendSlotAsync(CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var delay = Later(_nextSend, PausedUntil) - options.Clock.GetUtcNow();
            if (delay <= TimeSpan.Zero) return;
            await Task.Delay(TimerDelay(delay), options.Clock, ct).ConfigureAwait(false);
        }
    }

    private TimeSpan ChatInterval(bool group)
    {
        var groupInterval = group ? Interval(TimeSpan.TicksPerMinute, options.GroupMessagesPerMinute) : TimeSpan.Zero;
        return groupInterval > options.ChatInterval ? groupInterval : options.ChatInterval;
    }

    // System timers use whole milliseconds. Round up to avoid spinning for fractional intervals.
    private static TimeSpan TimerDelay(TimeSpan delay) =>
        TimeSpan.FromMilliseconds(Math.Ceiling(Math.Min(delay.TotalMilliseconds, TimeSpan.FromDays(1).TotalMilliseconds)));

    private DateTimeOffset PausedUntil => new(Interlocked.Read(ref _pauseTicks), TimeSpan.Zero);
    private void ExtendPause(DateTimeOffset? until)
    {
        if (until == null) return;
        long old;
        do { old = Interlocked.Read(ref _pauseTicks); }
        while (old < until.Value.UtcTicks && Interlocked.CompareExchange(ref _pauseTicks, until.Value.UtcTicks, old) != old);
    }

    private static TimeSpan Interval(long ticks, int count) => TimeSpan.FromTicks((ticks + count - 1) / count);
    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
