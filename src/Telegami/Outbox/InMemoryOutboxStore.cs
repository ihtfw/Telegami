namespace Telegami.Outbox;

/// <summary>In-process FIFO queues. Terminal receipts survive until the store is released.</summary>
public sealed class InMemoryOutboxStore : IMessageOutboxStore
{
    private readonly object _gate = new();
    private readonly Dictionary<long, Queue<Guid>> _chats = [];
    private readonly Dictionary<Guid, OutboxStatus> _receipts = [];
    private readonly Dictionary<Guid, (OutboxContent Content, byte[]? Bytes)> _messages = [];
    private DateTimeOffset? _pausedUntil;

    /// <inheritdoc/>
    public async Task EnqueueAsync(Guid id, OutboxContent content, Stream? upload, CancellationToken ct)
    {
        byte[]? bytes = null;
        if (upload != null)
        {
            using var buffer = new MemoryStream();
            await upload.CopyToAsync(buffer, ct).ConfigureAwait(false);
            bytes = buffer.ToArray();
        }
        lock (_gate)
        {
            ct.ThrowIfCancellationRequested();
            _receipts.Add(id, content.CreatePendingStatus(id));
            _messages.Add(id, (content, bytes));
            if (!_chats.TryGetValue(content.ChatId, out var queue))
                _chats[content.ChatId] = queue = new();
            queue.Enqueue(id);
        }
    }

    /// <inheritdoc/>
    public Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(_receipts.GetValueOrDefault(id));
    }

    /// <inheritdoc/>
    public Task<OutboxReservation> ReserveAsync(long chatId, DateTimeOffset now, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_chats.TryGetValue(chatId, out var queue))
                return Task.FromResult(new OutboxReservation());
            var status = _receipts[queue.Peek()];
            if (status.State != OutboxState.Pending || status.NextAttemptAt > now)
                return Task.FromResult(new OutboxReservation(RetryAt: status.NextAttemptAt));
            status = status with { State = OutboxState.Reserved, Attempts = status.Attempts + 1,
                NextAttemptAt = null, Error = null, TelegramErrorCode = null };
            _receipts[status.Id] = status;
            return Task.FromResult(new OutboxReservation(new(status, _messages[status.Id].Content)));
        }
    }

    /// <inheritdoc/>
    public Task<Stream> OpenAttachmentAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult<Stream>(new MemoryStream(_messages[id].Bytes!, writable: false));
    }

    /// <inheritdoc/>
    public Task SaveAsync(OutboxStatus status, DateTimeOffset? pausedUntil, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
        {
            SaveReceipt(status);
            if (_pausedUntil == null || pausedUntil > _pausedUntil) _pausedUntil = pausedUntil;
        }
        return Task.CompletedTask;
    }

    private void SaveReceipt(OutboxStatus status)
    {
        var previous = _receipts[status.Id];
        if (previous == status) return;
        if (previous.State is not (OutboxState.Reserved or OutboxState.Sending) ||
            previous.Attempts != status.Attempts || previous.ChatId != status.ChatId)
            throw new InvalidOperationException("The attempt is no longer reserved.");
        _receipts[status.Id] = status;
        if (status.State is OutboxState.Pending or OutboxState.Sending) return;
        var queue = _chats[status.ChatId];
        queue.Dequeue();
        if (queue.Count == 0) _chats.Remove(status.ChatId);
        _messages.Remove(status.Id);
    }

    /// <inheritdoc/>
    public Task<OutboxRecovery> RecoverAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
        {
            foreach (var queue in _chats.Values)
            {
                var head = _receipts[queue.Peek()];
                if (head.State == OutboxState.Reserved) _receipts[head.Id] = head with { State = OutboxState.Pending };
            }
            var interrupted = _chats.Values.Select(q => _receipts[q.Peek()])
                .Where(s => s.State == OutboxState.Sending)
                .Select(s => s with { State = OutboxState.Unknown, Error = "Dispatcher stopped during send." }).ToArray();
            foreach (var status in interrupted)
                SaveReceipt(status);
            return Task.FromResult(new OutboxRecovery(_chats.Keys.ToArray(), interrupted, _pausedUntil));
        }
    }
}
