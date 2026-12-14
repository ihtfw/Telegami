using System.Text.Json.Nodes;
using LiteDB;
using Telegami.Outbox;
using Telegami.Outbox.LiteDB;

namespace Telegami.Tests;

internal sealed class OutboxTestStore(bool durable) : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"outbox-{Guid.NewGuid():N}.db");
    private IMessageOutboxStore? _store;
    public IMessageOutboxStore Store => _store ??= durable ? new LiteDBOutboxStore(_path) : new InMemoryOutboxStore();
    public void Dispose()
    {
        (_store as IDisposable)?.Dispose();
        if (durable) File.Delete(_path);
    }
}

public class OutboxCompletionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public void LocalFileFactoriesKeepThePathCaptionAndTopic()
    {
        const string path = "reports/december.bin";
        var messages = new[]
        {
            OutboxMessage.PhotoFromFile(1, path, "caption", 17),
            OutboxMessage.VideoFromFile(1, path, "caption", 17),
            OutboxMessage.AudioFromFile(1, path, "caption", 17),
            OutboxMessage.DocumentFromFile(1, path, "caption", 17)
        };
        Assert.Equal(new[] { OutboxMessageKind.Photo, OutboxMessageKind.Video, OutboxMessageKind.Audio, OutboxMessageKind.Document },
            messages.Select(m => m.Kind));
        Assert.All(messages, m =>
        {
            Assert.Equal(path, m.FilePath);
            Assert.Null(m.Attachment);
            Assert.Equal("caption", m.Text);
            Assert.Equal(17, m.MessageThreadId);
        });
    }

    [Fact]
    public async Task RejectsConflictingTopicIdsBeforeOpeningAFile()
    {
        var outbox = new MessageOutbox(new InMemoryOutboxStore(), new(), new RecordingClient());
        var invalid = OutboxMessage.DocumentFromFile(1, "missing-file", messageThreadId: 7, directMessagesTopicId: 9);
        try { await Assert.ThrowsAsync<ArgumentException>(() => outbox.EnqueueAsync(invalid, Ct)); }
        finally { await outbox.StopAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentWaitsCanBeCancelledIndependently(bool durable)
    {
        using var fixture = new OutboxTestStore(durable);
        var client = new RecordingClient();
        var outbox = new MessageOutbox(fixture.Store, new(), client);
        try
        {
            await Assert.ThrowsAsync<KeyNotFoundException>(() => outbox.WaitForCompletionAsync(Guid.NewGuid(), Ct));
            var id = await outbox.EnqueueAsync(OutboxMessage.FromText(1, "hello"), Ct);
            using var cancel = new CancellationTokenSource();
            IMessageOutbox api = outbox;
            var combined = api.EnqueueAndWaitAsync(new(2, "accepted"), cancel.Token);
            var first = outbox.WaitForCompletionAsync(id, Ct);
            var cancelled = outbox.WaitForCompletionAsync(id, cancel.Token);
            var second = outbox.WaitForCompletionAsync(id, Ct);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => combined);
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
            await outbox.StartAsync();
            var receipts = await Task.WhenAll(first, second).WaitAsync(Timeout, Ct);
            var delivered = await outbox.WaitForCompletionAsync(id, Ct);
            Assert.All(receipts, s => Assert.Equal(delivered, s));
            Assert.Equal(OutboxState.Sent, delivered.State);
            // A sentinel in the same chat confirms the cancelled combined call still delivered once.
            await api.EnqueueAndWaitAsync(new(2, "after accepted"), Ct).WaitAsync(Timeout, Ct);
            Assert.Single(client.Messages, m => m.Text == "hello");
            Assert.Equal(new[] { "accepted", "after accepted" }, client.Messages.Where(m => m.Text != "hello").Select(m => m.Text));
        }
        finally { await outbox.StopAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoppingReleasesOutstandingWaitsAndPreservesPendingJob(bool durable)
    {
        using var fixture = new OutboxTestStore(durable);
        var outbox = new MessageOutbox(fixture.Store, new(), new RecordingClient());
        var id = await outbox.EnqueueAsync(new(1, "pending"), Ct);
        var waiting = outbox.WaitForCompletionAsync(id, Ct);
        await outbox.StopAsync().WaitAsync(Timeout, Ct);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Equal(OutboxState.Pending, (await fixture.Store.GetStatusAsync(id, Ct))?.State);
    }

    [Fact]
    public async Task DefaultInterfaceMethodsWorkWithAStatusOnlyImplementation()
    {
        var id = Guid.NewGuid();
        var fallback = new PollingOutbox(id);
        IMessageOutbox api = fallback;
        var receipt = await api.EnqueueAndWaitAsync(new(1, "hello"), Ct).WaitAsync(Timeout, Ct);
        Assert.Equal(OutboxState.Sent, receipt.State);
        Assert.Equal(id, receipt.Id);
        Assert.Equal(2, fallback.Reads);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => api.WaitForCompletionAsync(Guid.NewGuid(), Ct));
    }

    private sealed class PollingOutbox(Guid id) : IMessageOutbox
    {
        public int Reads { get; private set; }
        public Task<Guid> EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.FromResult(id);
        public Task<OutboxStatus?> GetStatusAsync(Guid jobId, CancellationToken cancellationToken) =>
            Task.FromResult<OutboxStatus?>(jobId == id ? new(id, 1, ++Reads == 1 ? OutboxState.Pending : OutboxState.Sent) : null);
    }

    [Fact]
    public async Task CompletionDuringAnOutstandingStatusReadIsNotLost()
    {
        var store = new DelayedStatusStore();
        var outbox = new MessageOutbox(store, new() { ChatInterval = TimeSpan.Zero }, new RecordingClient());
        try
        {
            store.HoldId = await outbox.EnqueueAsync(new(1, "first"), Ct);
            var next = await outbox.EnqueueAsync(new(1, "second"), Ct);
            var waiting = outbox.WaitForCompletionAsync(store.HoldId, Ct);
            await store.PendingRead.Task.WaitAsync(Timeout, Ct);
            await outbox.StartAsync();
            await outbox.WaitForCompletionAsync(next, Ct).WaitAsync(Timeout, Ct);
            // Both terminal notifications have already happened. Return the stale Pending snapshot.
            store.Release.TrySetResult();
            Assert.Equal(OutboxState.Sent, (await waiting.WaitAsync(Timeout, Ct)).State);
        }
        finally { store.Release.TrySetResult(); await outbox.StopAsync(); }
    }

    private sealed class DelayedStatusStore : IMessageOutboxStore
    {
        private readonly InMemoryOutboxStore _store = new();
        public Guid HoldId;
        public readonly TaskCompletionSource PendingRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken ct)
        {
            var snapshot = await _store.GetStatusAsync(id, ct);
            if (id == HoldId)
            {
                PendingRead.SetResult();
                await Release.Task.WaitAsync(ct);
            }
            return snapshot;
        }
        public Task EnqueueAsync(Guid id, OutboxContent content, Stream? upload, CancellationToken ct) =>
            _store.EnqueueAsync(id, content, upload, ct);
        public Task<OutboxRecovery> RecoverAsync(CancellationToken ct) => _store.RecoverAsync(ct);
        public Task<OutboxReservation> ReserveAsync(long chatId, DateTimeOffset now, CancellationToken ct) =>
            _store.ReserveAsync(chatId, now, ct);
        public Task<Stream> OpenAttachmentAsync(Guid id, CancellationToken ct) => _store.OpenAttachmentAsync(id, ct);
        public Task SaveAsync(OutboxStatus status, DateTimeOffset? pausedUntil, CancellationToken ct) =>
            _store.SaveAsync(status, pausedUntil, ct);
    }

    [Fact]
    public async Task ReopenedQueueDeliversOldPayloadsAndResolvesWaitsBySavedId()
    {
        var path = Path.Combine(Path.GetTempPath(), $"outbox-{Guid.NewGuid():N}.db");
        var legacy = Guid.NewGuid();
        var topic = Guid.NewGuid();
        var interrupted = Guid.NewGuid();
        const long directId = 5_000_000_000L;
        try
        {
            using (var writer = new LiteDBOutboxStore(path))
            {
                await writer.EnqueueAsync(legacy, OutboxContent.Snapshot(new(1, "legacy")), null, Ct);
                var channelMessage = OutboxMessage.FromText(2, "channel", directMessagesTopicId: directId)
                    with { DisableWebPagePreview = true };
                await writer.EnqueueAsync(topic, OutboxContent.Snapshot(channelMessage), null, Ct);
                await writer.EnqueueAsync(interrupted, OutboxContent.Snapshot(OutboxMessage.FromText(3, "forum", 17)), null, Ct);
                var reserved = (await writer.ReserveAsync(3, DateTimeOffset.UtcNow, Ct)).Attempt!.Status;
                await writer.SaveAsync(reserved with { State = OutboxState.Sending }, null, Ct);
            }
            // Recreate a job written before topic IDs and link preview settings were supported.
            using (var db = new LiteDatabase(path))
            {
                var jobs = db.GetCollection("jobs");
                var row = jobs.FindById(legacy);
                foreach (var field in new[] { "payload", "receipt" })
                {
                    var json = JsonNode.Parse(row[field].AsString)!.AsObject();
                    json.Remove("MessageThreadId");
                    json.Remove("DirectMessagesTopicId");
                    json.Remove("DisableWebPagePreview");
                    row[field] = json.ToJsonString();
                }
                jobs.Update(row);
            }
            using (var reopened = new LiteDBOutboxStore(path))
            {
                var client = new RecordingClient();
                var outbox = new MessageOutbox(reopened, new(), client);
                try
                {
                    var old = outbox.WaitForCompletionAsync(legacy, Ct);
                    var addressed = outbox.WaitForCompletionAsync(topic, Ct);
                    var uncertain = outbox.WaitForCompletionAsync(interrupted, Ct);
                    await outbox.StartAsync();
                    await Task.WhenAll(old, addressed, uncertain).WaitAsync(Timeout, Ct);
                    Assert.Equal(OutboxState.Unknown, (await uncertain).State);
                    Assert.Equal(17, (await uncertain).MessageThreadId);
                    Assert.Equal(directId, (await addressed).DirectMessagesTopicId);
                    Assert.Equal(OutboxState.Sent, (await old).State);
                    Assert.Null((await old).MessageThreadId);
                    var oldRequest = Assert.Single(client.Messages, r => r.Text == "legacy");
                    Assert.Null(oldRequest.MessageThreadId);
                    Assert.Null(oldRequest.DirectMessagesTopicId);
                    Assert.Null(oldRequest.LinkPreviewOptions);
                    var channelRequest = Assert.Single(client.Messages, r => r.Text == "channel");
                    Assert.Equal(directId, channelRequest.DirectMessagesTopicId);
                    Assert.True(channelRequest.LinkPreviewOptions?.IsDisabled);
                }
                finally { await outbox.StopAsync(); }
            }
            using var reader = new LiteDBOutboxStore(path);
            var offline = new MessageOutbox(reader, new(), new RecordingClient());
            try { Assert.Equal(OutboxState.Sent, (await offline.WaitForCompletionAsync(topic, Ct)).State); }
            finally { await offline.StopAsync(); }
        }
        finally { File.Delete(path); }
    }
}
