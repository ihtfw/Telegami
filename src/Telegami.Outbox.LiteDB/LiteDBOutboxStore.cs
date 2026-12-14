using System.Globalization;
using LiteDB;
using Json = System.Text.Json.JsonSerializer;

namespace Telegami.Outbox.LiteDB;

/// <summary>Single-process outbox for one bot. Each upload is staged before its queue entry becomes visible.</summary>
public sealed class LiteDBOutboxStore : IMessageOutboxStore, IDisposable
{
    private readonly LiteDatabase _db;
    private readonly ILiteCollection<BsonDocument> _jobs;
    private readonly ILiteCollection<BsonDocument> _garbage;
    private readonly ILiteCollection<BsonDocument> _settings;
    private readonly object _gate = new();
    private long _sequence;

    /// <summary>Open a dedicated queue database and clean up interrupted file operations.</summary>
    public LiteDBOutboxStore(string fileName)
    {
        _db = new LiteDatabase(new ConnectionString { Filename = fileName, Connection = ConnectionType.Direct });
        try
        {
            _jobs = _db.GetCollection("jobs");
            _garbage = _db.GetCollection("attachmentCleanup");
            _settings = _db.GetCollection("settings");
            _jobs.EnsureIndex("queueKey");
            _jobs.EnsureIndex("claimed");
            _sequence = _settings.FindById("sequence")?["value"].AsInt64 ?? 0;
            foreach (var marker in _garbage.FindAll().ToArray()) RemoveUpload(marker["_id"].AsGuid);
        }
        catch { _db.Dispose(); throw; }
    }

    /// <inheritdoc/>
    public async Task EnqueueAsync(Guid id, OutboxContent content, Stream? upload, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (upload != null)
        {
            Transaction(() =>
            {
                if (_jobs.Exists(Query.EQ("_id", id))) throw new InvalidOperationException("This job ID already exists.");
                _garbage.Insert(new BsonDocument { ["_id"] = id });
            });
            try
            {
                using var output = _db.FileStorage.OpenWrite(id.ToString("N"), content.FileName);
                await upload.CopyToAsync(output, ct).ConfigureAwait(false);
            }
            catch { RemoveUpload(id); throw; }
        }
        try
        {
            var payload = Json.Serialize(content);
            Transaction(() =>
            {
                ct.ThrowIfCancellationRequested();
                var sequence = checked(++_sequence);
                _settings.Upsert(new BsonDocument { ["_id"] = "sequence", ["value"] = sequence });
                _jobs.Insert(new BsonDocument
                {
                    ["_id"] = id, ["chat"] = content.ChatId,
                    ["queueKey"] = Prefix(content.ChatId) + sequence.ToString("D19", CultureInfo.InvariantCulture),
                    ["receipt"] = Json.Serialize(content.CreatePendingStatus(id)),
                    ["payload"] = payload, ["upload"] = upload != null, ["claimed"] = false
                });
                if (upload != null) _garbage.Delete(id);
            });
        }
        catch { if (upload != null) RemoveUpload(id); throw; }
    }

    /// <inheritdoc/>
    public Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var row = _jobs.FindById(id);
        return Task.FromResult(row == null ? null : Receipt(row));
    }

    /// <inheritdoc/>
    public Task<OutboxReservation> ReserveAsync(long chatId, DateTimeOffset now, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var prefix = Prefix(chatId);
            var row = _jobs.Find(Query.Between("queueKey", prefix, prefix + "9999999999999999999"), limit: 1).FirstOrDefault();
            if (row == null) return Task.FromResult(new OutboxReservation());
            var status = Receipt(row);
            if (status.State != OutboxState.Pending || status.NextAttemptAt > now)
                return Task.FromResult(new OutboxReservation(RetryAt: status.NextAttemptAt));
            var content = Json.Deserialize<OutboxContent>(row["payload"].AsString)!;
            status = status with { State = OutboxState.Reserved, Attempts = status.Attempts + 1,
                NextAttemptAt = null, Error = null, TelegramErrorCode = null };
            row["receipt"] = Json.Serialize(status);
            row["claimed"] = true;
            _jobs.Update(row);
            return Task.FromResult(new OutboxReservation(new(status, content)));
        }
    }

    /// <inheritdoc/>
    public Task<Stream> OpenAttachmentAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<Stream>(_db.FileStorage.OpenRead(id.ToString("N")));
    }

    /// <inheritdoc/>
    public Task SaveAsync(OutboxStatus status, DateTimeOffset? pausedUntil, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cleanup = false;
        Transaction(() =>
        {
            var row = _jobs.FindById(status.Id) ?? throw new KeyNotFoundException();
            var previous = Receipt(row);
            if (pausedUntil != null && pausedUntil.Value.UtcTicks > PauseTicks())
                _settings.Upsert(new BsonDocument { ["_id"] = "pause", ["value"] = pausedUntil.Value.UtcTicks });
            if (previous == status) return;
            if (previous.State is not (OutboxState.Reserved or OutboxState.Sending) ||
                previous.Attempts != status.Attempts || previous.ChatId != status.ChatId)
                throw new InvalidOperationException("The attempt is no longer reserved.");
            row["receipt"] = Json.Serialize(status);
            row["claimed"] = status.State == OutboxState.Sending;
            if (status.State is not (OutboxState.Pending or OutboxState.Sending))
            {
                row.Remove("queueKey");
                row.Remove("payload");
                cleanup = row["upload"].AsBoolean;
                if (cleanup) _garbage.Upsert(new BsonDocument { ["_id"] = status.Id });
            }
            _jobs.Update(row);
        });
        if (cleanup) RemoveUpload(status.Id);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task<OutboxRecovery> RecoverAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var active = _jobs.Find(Query.EQ("claimed", true)).Select(Receipt).ToArray();
        foreach (var status in active.Where(s => s.State == OutboxState.Reserved))
            await SaveAsync(status with { State = OutboxState.Pending }, null, ct).ConfigureAwait(false);
        var interrupted = active.Where(s => s.State == OutboxState.Sending)
            .Select(s => s with { State = OutboxState.Unknown, Error = "Dispatcher stopped during send." }).ToArray();
        foreach (var status in interrupted)
            await SaveAsync(status, null, ct).ConfigureAwait(false);
        var chats = _jobs.Find(Query.GT("queueKey", "")).Select(row => row["chat"].AsInt64).Distinct().ToArray();
        var pause = PauseTicks();
        return new(chats, interrupted, pause == 0 ? null : new DateTimeOffset(pause, TimeSpan.Zero));
    }

    private void RemoveUpload(Guid id)
    {
        var key = id.ToString("N");
        // A crash before FileStorage publishes file metadata can leave committed chunks on disk.
        if (!_db.FileStorage.Delete(key))
            _db.GetCollection("_chunks").DeleteMany(Query.EQ("_id.f", key));
        _garbage.Delete(id);
    }

    private void Transaction(Action action)
    {
        lock (_gate)
        {
            _db.BeginTrans();
            try { action(); _db.Commit(); }
            catch { _db.Rollback(); throw; }
        }
    }

    private long PauseTicks() => _settings.FindById("pause")?["value"].AsInt64 ?? 0;
    private static OutboxStatus Receipt(BsonDocument row) => Json.Deserialize<OutboxStatus>(row["receipt"].AsString)!;
    private static string Prefix(long chatId) => chatId.ToString(CultureInfo.InvariantCulture) + "/";
    /// <inheritdoc/>
    public void Dispose() => _db.Dispose();
}
