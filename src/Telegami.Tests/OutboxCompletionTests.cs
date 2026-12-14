using System.Text.Json.Nodes;
using LiteDB;
using Telegami.Outbox;
using Telegami.Outbox.LiteDB;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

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
            var resultWait = api.EnqueueAndWaitForResultAsync(new(2, "accepted for result"), cancel.Token);
            var first = outbox.WaitForCompletionAsync(id, Ct);
            var cancelled = outbox.WaitForCompletionAsync(id, cancel.Token);
            var second = outbox.WaitForCompletionAsync(id, Ct);
            await cancel.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => combined);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resultWait);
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
            Assert.Equal(new[] { "accepted", "accepted for result", "after accepted" },
                client.Messages.Where(m => m.Text != "hello").Select(m => m.Text));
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
        var resultWait = outbox.EnqueueAndWaitForResultAsync(new(2, "also pending"), Ct);
        await outbox.StopAsync().WaitAsync(Timeout, Ct);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resultWait);
        Assert.Equal(OutboxState.Pending, (await fixture.Store.GetStatusAsync(id, Ct))?.State);
        Assert.Contains(2L, (await fixture.Store.RecoverAsync(Ct)).PendingChats);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => outbox.EnqueueAndWaitForResultAsync(new(3, "closed"), Ct));
    }

    [Fact]
    public async Task DefaultInterfaceMethodsWorkWithAStatusOnlyImplementation()
    {
        var id = Guid.NewGuid();
        var fallback = new PollingOutbox(id);
        IMessageOutbox api = fallback;
        await Assert.ThrowsAsync<NotSupportedException>(() => api.EnqueueAndWaitForResultAsync(new(1, "unsupported"), Ct));
        Assert.Equal(0, fallback.Enqueues);
        var receipt = await api.EnqueueAndWaitAsync(new(1, "hello"), Ct).WaitAsync(Timeout, Ct);
        Assert.Equal(OutboxState.Sent, receipt.State);
        Assert.Equal(id, receipt.Id);
        Assert.Equal(2, fallback.Reads);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => api.WaitForCompletionAsync(Guid.NewGuid(), Ct));
    }

    private sealed class PollingOutbox(Guid id) : IMessageOutbox
    {
        public int Reads { get; private set; }
        public int Enqueues { get; private set; }
        public Task<Guid> EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Enqueues++;
            return Task.FromResult(id);
        }
        public Task<OutboxStatus?> GetStatusAsync(Guid jobId, CancellationToken cancellationToken) =>
            Task.FromResult<OutboxStatus?>(jobId == id ? new(id, 1, ++Reads == 1 ? OutboxState.Pending : OutboxState.Sent) : null);
    }

    [Fact]
    public async Task CompletionDuringAnOutstandingStatusReadIsNotLost()
    {
        Guid holdId = default;
        var pendingRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new ControlledStore
        {
            AfterRead = async (status, ct) =>
            {
                if (status?.Id != holdId) return;
                pendingRead.SetResult();
                await release.Task.WaitAsync(ct);
            }
        };
        var outbox = new MessageOutbox(store, new() { ChatInterval = TimeSpan.Zero }, new RecordingClient());
        try
        {
            holdId = await outbox.EnqueueAsync(new(1, "first"), Ct);
            var next = await outbox.EnqueueAsync(new(1, "second"), Ct);
            var waiting = outbox.WaitForCompletionAsync(holdId, Ct);
            await pendingRead.Task.WaitAsync(Timeout, Ct);
            await outbox.StartAsync();
            await outbox.WaitForCompletionAsync(next, Ct).WaitAsync(Timeout, Ct);
            // Both terminal notifications have already happened. Return the stale Pending snapshot.
            release.TrySetResult();
            Assert.Equal(OutboxState.Sent, (await waiting.WaitAsync(Timeout, Ct)).State);
        }
        finally { release.TrySetResult(); await outbox.StopAsync(); }
    }

    [Fact]
    public async Task IdenticalMessagesGetTheirOwnTelegramResponseEvenWhenDeliveryPrecedesEnqueueReturn()
    {
        var published = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new ControlledStore
        {
            AfterEnqueue = (id, ct) => published.TrySetResult(id) ? release.Task.WaitAsync(ct) : Task.CompletedTask
        };
        var date = new DateTime(2024, 12, 1, 13, 30, 0, DateTimeKind.Utc);
        var firstResponse = new Message { Id = 51, Text = "Report ready", Chat = TestBot.Chat, Date = date };
        var secondResponse = new Message { Id = 52, Text = "Report ready", Chat = TestBot.Chat, Date = date.AddMinutes(1) };
        var responses = new Queue<Message>([firstResponse, secondResponse]);
        var outbox = new MessageOutbox(store, new() { ChatInterval = TimeSpan.Zero }, new OutboxTestClient((request, _) =>
        {
            var send = Assert.IsType<SendMessageRequest>(request);
            Assert.Equal("<b>Report ready</b>", send.Text);
            Assert.Equal(ParseMode.Html, send.ParseMode);
            return Task.FromResult(responses.Dequeue());
        }));
        try
        {
            await outbox.StartAsync();
            var message = OutboxMessage.FromText(TestBot.Chat.Id, "<b>Report ready</b>") with { ParseMode = ParseMode.Html, IsGroup = false };
            var first = outbox.EnqueueAndWaitForResultAsync(message, Ct);
            var firstId = await published.Task.WaitAsync(Timeout, Ct);
            // The second enqueue wakes this chat while the first enqueue is still returning from storage.
            var second = await outbox.EnqueueAndWaitForResultAsync(message, Ct).WaitAsync(Timeout, Ct);
            Assert.NotEqual(firstId, second.Status.Id);
            Assert.Same(secondResponse, second.Message);
            Assert.Equal(secondResponse.Id, second.Status.TelegramMessageId);
            var saved = await outbox.GetStatusAsync(firstId, Ct);
            Assert.Equal(OutboxState.Sent, saved?.State);
            Assert.False(first.IsCompleted);
            release.SetResult();
            var result = await first.WaitAsync(Timeout, Ct);
            Assert.Equal(saved, result.Status);
            Assert.NotNull(result.Message);
            Assert.Same(firstResponse, result.Message);
            Assert.Equal("Report ready", result.Message.Text);
            Assert.Equal(date, result.Message.Date);
            Assert.Equal(result.Message.Id, result.Status.TelegramMessageId);
        }
        finally { release.TrySetResult(); await outbox.StopAsync(); }
    }

    [Fact]
    public async Task RetryingTerminalSaveKeepsTheOriginalResponseAndSendsOnlyOnce()
    {
        var retry = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sentWrites = 0;
        var store = new ControlledStore
        {
            BeforeSave = (status, ct) =>
            {
                if (status.State != OutboxState.Sent) return Task.CompletedTask;
                if (++sentWrites == 1) throw new IOException("Receipt write failed");
                retry.TrySetResult(status.Id);
                return release.Task.WaitAsync(ct);
            }
        };
        var sends = 0;
        var response = new Message { Id = 17, Chat = TestBot.Chat };
        var outbox = new MessageOutbox(store, new(), new OutboxTestClient((_, _) =>
        {
            sends++;
            return Task.FromResult(response);
        }));
        try
        {
            await outbox.StartAsync();
            var waiting = outbox.EnqueueAndWaitForResultAsync(new(1, "hello"), Ct);
            var id = await retry.Task.WaitAsync(Timeout, Ct);
            Assert.Equal(OutboxState.Sending, (await outbox.GetStatusAsync(id, Ct))?.State);
            Assert.False(waiting.IsCompleted);
            release.SetResult();
            var result = await waiting.WaitAsync(Timeout, Ct);
            Assert.Same(response, result.Message);
            Assert.Equal(response.Id, result.Status.TelegramMessageId);
            Assert.Equal(1, result.Status.Attempts);
            Assert.Equal(result.Status, await outbox.GetStatusAsync(id, Ct));
            Assert.Equal(2, sentWrites);
            Assert.Equal(1, sends);
        }
        finally { release.TrySetResult(); await outbox.StopAsync(); }
    }

    private sealed class ControlledStore : IMessageOutboxStore
    {
        private readonly InMemoryOutboxStore _store = new();
        public Func<Guid, CancellationToken, Task>? AfterEnqueue { get; init; }
        public Func<OutboxStatus?, CancellationToken, Task>? AfterRead { get; init; }
        public Func<OutboxStatus, CancellationToken, Task>? BeforeSave { get; init; }

        public async Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken ct)
        {
            var snapshot = await _store.GetStatusAsync(id, ct);
            if (AfterRead != null) await AfterRead(snapshot, ct);
            return snapshot;
        }
        public async Task EnqueueAsync(Guid id, OutboxContent content, Stream? upload, CancellationToken ct)
        {
            await _store.EnqueueAsync(id, content, upload, ct);
            if (AfterEnqueue != null) await AfterEnqueue(id, ct);
        }
        public Task<OutboxRecovery> RecoverAsync(CancellationToken ct) => _store.RecoverAsync(ct);
        public Task<OutboxReservation> ReserveAsync(long chatId, DateTimeOffset now, CancellationToken ct) =>
            _store.ReserveAsync(chatId, now, ct);
        public Task<Stream> OpenAttachmentAsync(Guid id, CancellationToken ct) => _store.OpenAttachmentAsync(id, ct);
        public async Task SaveAsync(OutboxStatus status, DateTimeOffset? pausedUntil, CancellationToken ct)
        {
            if (BeforeSave != null) await BeforeSave(status, ct);
            await _store.SaveAsync(status, pausedUntil, ct);
        }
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
