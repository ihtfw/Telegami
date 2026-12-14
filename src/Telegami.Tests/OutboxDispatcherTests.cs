using System.Collections.Concurrent;
using System.Diagnostics;
using Telegami.Outbox;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Telegami.Tests;

internal sealed class OutboxTestClient(Func<object, CancellationToken, Task<Message>> send) : TelegramBotClient("123:local-test")
{
    public override async Task<TResponse> SendRequest<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        => (TResponse)(object)await send(request, cancellationToken);
}

public class OutboxDispatcherTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisablesLinkPreviewsPerTextMessage(bool durable)
    {
        using var fixture = new OutboxTestStore(durable);
        var client = new RecordingClient();
        var outbox = new MessageOutbox(fixture.Store, new() { ChatInterval = TimeSpan.Zero }, client);
        try
        {
            var message = OutboxMessage.FromText(1, "https://example.org/report");
            await outbox.EnqueueAsync(message with { DisableWebPagePreview = true }, Ct);
            var last = await outbox.EnqueueAsync(message, Ct);
            await outbox.StartAsync();
            await outbox.WaitForCompletionAsync(last, Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct);
            Assert.Collection(client.Messages,
                disabled => Assert.True(disabled.LinkPreviewOptions?.IsDisabled),
                standard => Assert.Null(standard.LinkPreviewOptions));
        }
        finally { await outbox.StopAsync(); }
    }

    [Fact]
    public async Task FloodWaitClampsCustomPolicyAndPausesEveryChat()
    {
        var clock = new ManualClock();
        var calls = new ConcurrentQueue<(string Text, DateTimeOffset Time)>();
        var client = new OutboxTestClient((request, _) =>
        {
            calls.Enqueue((((SendMessageRequest)request).Text, clock.GetUtcNow()));
            if (calls.Count == 1) throw new ApiRequestException("Flood control", 429, new ResponseParameters { RetryAfter = 5 });
            return Task.FromResult(new Message { Id = 87, Chat = TestBot.Chat });
        });
        var outbox = new MessageOutbox(new InMemoryOutboxStore(), new()
        {
            Clock = clock, RetryPolicy = error => error.Attempt.Status.Attempts == 1
                ? OutboxDecision.Retry(TimeSpan.Zero) : OutboxDecision.Failed
        }, client);
        try
        {
            var first = await outbox.EnqueueAsync(new(1, "first"), Ct);
            await outbox.EnqueueAsync(new(1, "second"), Ct);
            await outbox.StartAsync();
            await UntilAsync(async () => (await outbox.GetStatusAsync(first, Ct))?.NextAttemptAt != null);
            var due = (await outbox.GetStatusAsync(first, Ct))!.NextAttemptAt!.Value;
            await outbox.EnqueueAsync(new(2, "other chat"), Ct);
            clock.Advance(TimeSpan.FromSeconds(4));
            Assert.Single(calls);
            await UntilAsync(() => Task.FromResult(calls.Count == 4), clock);
            Assert.All(calls.Skip(1), item => Assert.True(item.Time >= due));
            Assert.Equal(new[] { "first", "first", "second" }, calls.Where(c => c.Text != "other chat").Select(c => c.Text));
            var receipt = await outbox.GetStatusAsync(first, Ct);
            Assert.Equal(87, receipt!.TelegramMessageId);
            Assert.Equal(2, receipt.Attempts);
        }
        finally { await outbox.StopAsync(); }
    }

    [Fact]
    public async Task PacesBotAndGroupsWhileOtherChatsPassAnActiveUpload()
    {
        var clock = new ManualClock();
        var calls = new ConcurrentQueue<(string Text, DateTimeOffset Time)>();
        var response = new Message { Id = 1, Chat = TestBot.Chat };
        var upload = new TaskCompletionSource<Message>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new OutboxTestClient((request, token) =>
        {
            var text = request is SendDocumentRequest ? "upload" : ((SendMessageRequest)request).Text;
            calls.Enqueue((text, clock.GetUtcNow()));
            return text == "upload" ? upload.Task.WaitAsync(token) : Task.FromResult(response);
        });
        var outbox = new MessageOutbox(new InMemoryOutboxStore(), new()
        {
            Clock = clock, MessagesPerSecond = 2, MaxParallelSends = 2
        }, client);
        try
        {
            await outbox.EnqueueAsync(OutboxMessage.Document(-1, "existing", messageThreadId: 10), Ct);
            await outbox.EnqueueAsync(OutboxMessage.FromText(-1, "group next", messageThreadId: 20), Ct);
            await outbox.EnqueueAsync(new(2, "private"), Ct);
            await outbox.EnqueueAsync(new(2, "private next"), Ct);
            await outbox.StartAsync();
            await UntilAsync(() => Task.FromResult(calls.Count >= 3), clock);
            Assert.Equal(new[] { "upload", "private", "private next" }, calls.Select(c => c.Text));
            upload.SetResult(response);
            await UntilAsync(() => Task.FromResult(calls.Count == 4), clock);
            var timestamps = calls.Select(c => c.Time).ToArray();
            for (var i = 1; i < timestamps.Length; i++)
                Assert.True(timestamps[i] - timestamps[i - 1] >= TimeSpan.FromMilliseconds(500));
            Assert.True(timestamps[2] - timestamps[1] >= TimeSpan.FromSeconds(1));
            Assert.True(timestamps[3] - timestamps[0] >= TimeSpan.FromSeconds(3));
        }
        finally { await outbox.StopAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TerminalErrorsPersistBeforeCallbackAndHandlerFailureDoesNotStopDispatch(bool durable)
    {
        using var fixture = new OutboxTestStore(durable);
        var store = fixture.Store;
        var clock = new ManualClock();
        var failures = new ConcurrentQueue<OutboxStatus?>();
        var waits = new Dictionary<OutboxState, Task<OutboxSendResult>>();
        var outbox = new MessageOutbox(store, new()
        {
            Clock = clock,
            OnFailedAsync = async status =>
            {
                // The callback can await a waiter that subscribed before dispatch.
                await waits[status.State].WaitAsync(TimeSpan.FromSeconds(5), Ct);
                failures.Enqueue(await store.GetStatusAsync(status.Id, Ct));
                throw new InvalidOperationException("Application callback failed");
            }
        }, new OutboxTestClient((request, _) => ((SendMessageRequest)request).Text switch
        {
            "blocked" => throw new ApiRequestException("Blocked", 403),
            "timeout" => throw new TimeoutException("Lost response"),
            _ => Task.FromResult(new Message { Id = 123, Chat = TestBot.Chat })
        }));
        try
        {
            IMessageOutbox api = outbox;
            var blocked = api.EnqueueAndWaitForResultAsync(OutboxMessage.FromText(1, "blocked", messageThreadId: 7), Ct);
            var timeout = api.EnqueueAndWaitForResultAsync(OutboxMessage.FromText(1, "timeout", messageThreadId: 8), Ct);
            waits.Add(OutboxState.Failed, blocked);
            waits.Add(OutboxState.Unknown, timeout);
            var good = api.EnqueueAndWaitAsync(new(1, "delivered"), Ct);
            await outbox.StartAsync();
            await UntilAsync(() => Task.FromResult(good.IsCompleted), clock);
            var sent = await good;
            Assert.Equal(OutboxState.Sent, sent.State);
            Assert.Equal(123, sent.TelegramMessageId);
            Assert.Equal(sent, await api.WaitForCompletionAsync(sent.Id, Ct));
            var results = await Task.WhenAll(blocked, timeout);
            Assert.All(results, result => Assert.Null(result.Message));
            Assert.Equal(results.Select(r => r.Status), failures.ToArray());
            Assert.Equal(new[] { OutboxState.Failed, OutboxState.Unknown }, failures.Select(s => s!.State));
            Assert.Equal(403, failures.First()!.TelegramErrorCode);
            Assert.Equal("Blocked", failures.First()!.Error);
            Assert.Equal("Lost response", failures.Last()!.Error);
            Assert.Equal(new int?[] { 7, 8 }, failures.Select(s => s!.MessageThreadId));
        }
        finally { await outbox.StopAsync(); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DispatchesMediaAndCapturedFormatting(bool durable, bool channelDirectMessages)
    {
        int? threadId = channelDirectMessages ? null : 17;
        long? directId = channelDirectMessages ? 5_000_000_000L : null;
        var path = Path.Combine(Path.GetTempPath(), $"outbox-{Guid.NewGuid():N}.db");
        try
        {
            using var db = durable ? new Outbox.LiteDB.LiteDBOutboxStore(path) : null;
            IMessageOutboxStore store = db is null ? new InMemoryOutboxStore() : db;
            var clock = new ManualClock();
            var seen = new ConcurrentQueue<object>();
            var receivedBytes = new MemoryStream();
            var documentAttempts = 0;
            var responses = new List<Message>();
            var outbox = new MessageOutbox(store, new() { Clock = clock }, new OutboxTestClient(async (request, token) =>
            {
                seen.Enqueue(request);
                if (request is SendDocumentRequest { Document: InputFileStream file })
                {
                    await file.Content.CopyToAsync(receivedBytes, token);
                    if (++documentAttempts == 1)
                        throw new ApiRequestException("Flood", 429, new ResponseParameters { RetryAfter = 1 });
                }
                var response = new Message { Id = 42 + responses.Count, Chat = TestBot.Chat };
                responses.Add(response);
                return response;
            }));
            try
            {
                var text = outbox.EnqueueAndWaitForResultAsync(OutboxMessage.FromText(1, "*hello*", threadId, directId) with { ParseMode = ParseMode.MarkdownV2,
                    Buttons = new InlineKeyboardMarkup(InlineKeyboardButton.WithCallbackData("Next", "go")) }, Ct);
                var photo = outbox.EnqueueAndWaitForResultAsync(OutboxMessage.Photo(1, "photo-id", "photo", threadId, directId), Ct);
                var video = outbox.EnqueueAndWaitForResultAsync(OutboxMessage.Video(1, "https://example.org/v.mp4", "video", threadId, directId), Ct);
                var audio = outbox.EnqueueAndWaitForResultAsync(OutboxMessage.Audio(1, "audio-id", "audio", threadId, directId), Ct);
                using var stream = new MemoryStream([1, 2, 3]);
                var document = outbox.EnqueueAndWaitForResultAsync(OutboxMessage.Document(1, InputFile.FromStream(stream, "report.bin"),
                    "doc", threadId, directId), Ct);
                var deliveries = Task.WhenAll(text, photo, video, audio, document);
                await outbox.StartAsync();
                await UntilAsync(() => Task.FromResult(seen.OfType<SendDocumentRequest>().Any()), clock);
                Assert.False(document.IsCompleted);
                await UntilAsync(() => Task.FromResult(deliveries.IsCompleted), clock);
                var results = await deliveries;
                Assert.Equal(results.Length, responses.Count);
                for (var i = 0; i < results.Length; i++)
                {
                    Assert.Same(responses[i], results[i].Message);
                    Assert.Equal(OutboxState.Sent, results[i].Status.State);
                    Assert.Equal(responses[i].Id, results[i].Status.TelegramMessageId);
                }
                var receipt = (await document).Status;
                Assert.Equal((threadId, directId), (receipt.MessageThreadId, receipt.DirectMessagesTopicId));
                Assert.Equal(2, receipt.Attempts);
                Assert.All(seen, request => Assert.Equal((threadId, directId), GetTopic(request)));
                Assert.Collection(seen,
                    r => { var text = Assert.IsType<SendMessageRequest>(r); Assert.Equal(ParseMode.MarkdownV2, text.ParseMode);
                        Assert.Equal("go", Assert.IsType<InlineKeyboardMarkup>(text.ReplyMarkup).InlineKeyboard.Single().Single().CallbackData); },
                    r => Assert.Equal("photo-id", Assert.IsType<InputFileId>(Assert.IsType<SendPhotoRequest>(r).Photo).Id),
                    r => Assert.Equal("https://example.org/v.mp4", Assert.IsType<InputFileUrl>(Assert.IsType<SendVideoRequest>(r).Video).Url.ToString()),
                    r => Assert.Equal("audio", Assert.IsType<SendAudioRequest>(r).Caption),
                    r => Assert.Equal("doc", Assert.IsType<SendDocumentRequest>(r).Caption),
                    r => Assert.Equal("report.bin", Assert.IsType<InputFileStream>(Assert.IsType<SendDocumentRequest>(r).Document).FileName));
                Assert.Equal(new byte[] { 1, 2, 3, 1, 2, 3 }, receivedBytes.ToArray());
            }
            finally { await outbox.StopAsync(); receivedBytes.Dispose(); }
        }
        finally { File.Delete(path); }
    }

    private static (int?, long?) GetTopic(object request) => request switch
    {
        SendMessageRequest r => (r.MessageThreadId, r.DirectMessagesTopicId),
        SendPhotoRequest r => (r.MessageThreadId, r.DirectMessagesTopicId),
        SendVideoRequest r => (r.MessageThreadId, r.DirectMessagesTopicId),
        SendAudioRequest r => (r.MessageThreadId, r.DirectMessagesTopicId),
        SendDocumentRequest r => (r.MessageThreadId, r.DirectMessagesTopicId),
        _ => throw new ArgumentException("Unexpected send request.", nameof(request))
    };

    private static async Task UntilAsync(Func<Task<bool>> condition, ManualClock? clock = null)
    {
        var timeout = Stopwatch.StartNew();
        while (!await condition())
        {
            Assert.True(timeout.Elapsed < TimeSpan.FromSeconds(10), "Timed out waiting for outbox.");
            clock?.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(1, Ct);
        }
    }

    // The dispatcher uses only one-shot timers. Advancing time fires due timers outside the clock lock.
    private sealed class ManualClock : TimeProvider
    {
        private readonly Dictionary<ManualTimer, DateTimeOffset> _timers = [];
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() { lock (_timers) return _now; }
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, () => callback(state));
            timer.Change(dueTime, period);
            return timer;
        }
        public void Advance(TimeSpan by)
        {
            ManualTimer[] due;
            lock (_timers)
            {
                _now += by;
                due = _timers.Where(p => p.Value <= _now).Select(p => p.Key).ToArray();
                foreach (var timer in due) _timers.Remove(timer);
            }
            foreach (var timer in due) timer.Fire();
        }
        private sealed class ManualTimer(ManualClock clock, Action fire) : ITimer
        {
            public void Fire() => fire();
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock._timers)
                {
                    if (dueTime == Timeout.InfiniteTimeSpan) clock._timers.Remove(this);
                    else clock._timers[this] = clock._now + dueTime;
                }
                return true;
            }
            public void Dispose() { lock (clock._timers) clock._timers.Remove(this); }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
