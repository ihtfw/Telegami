using LiteDB;
using Microsoft.Extensions.DependencyInjection;
using Telegami.Extensions;
using Telegami.Outbox;
using Telegami.Outbox.LiteDB;
using Telegram.Bot.Types;

namespace Telegami.Tests;

public class OutboxStoreTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static OutboxContent Text(long chat, string text) => OutboxContent.Snapshot(new(chat, text));
    private static string NewPath() => Path.Combine(Path.GetTempPath(), $"outbox-{Guid.NewGuid():N}.db");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChatHeadControlsOrderAndOtherChatsProgress(bool durable)
    {
        var path = NewPath();
        try
        {
            using var db = durable ? new LiteDBOutboxStore(path) : null;
            IMessageOutboxStore store = db is null ? new InMemoryOutboxStore() : db;
            var now = DateTimeOffset.UtcNow;
            var first = Guid.NewGuid();
            var next = Guid.NewGuid();
            await store.EnqueueAsync(first, Text(1, "first"), null, Ct);
            await store.EnqueueAsync(next, Text(1, "second"), null, Ct);
            await store.EnqueueAsync(Guid.NewGuid(), Text(10, "another chat"), null, Ct);
            var contenders = await Task.WhenAll(Enumerable.Range(0, 5)
                .Select(_ => Task.Run(() => store.ReserveAsync(1, now, Ct), Ct)));
            var head = Assert.Single(contenders, r => r.Attempt != null).Attempt!.Status;
            Assert.Equal(first, head.Id);
            var due = now.AddMinutes(1);
            await store.SaveAsync(head with { State = OutboxState.Pending, NextAttemptAt = due }, due, Ct);
            Assert.Equal(due, (await store.ReserveAsync(1, now, Ct)).RetryAt);
            Assert.Equal("another chat", (await store.ReserveAsync(10, now, Ct)).Attempt?.Content.Text);
            head = (await store.ReserveAsync(1, due, Ct)).Attempt!.Status;
            Assert.Equal(2, head.Attempts);
            var sent = head with { State = OutboxState.Sent, TelegramMessageId = 42 };
            await store.SaveAsync(sent, null, Ct);
            await store.SaveAsync(sent, null, Ct);
            Assert.Equal(sent, await store.GetStatusAsync(first, Ct));
            Assert.Equal(next, (await store.ReserveAsync(1, due, Ct)).Attempt!.Status.Id);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NamedBotsIsolateReceiptsAndOwnUploadedBytes(bool durable)
    {
        var directory = Directory.CreateTempSubdirectory("telegami-outbox-");
        try
        {
            var services = new ServiceCollection();
            foreach (var name in new[] { "first", "second" })
            {
                var builder = services.AddTelegamiBot(name, "123:test");
                if (durable) builder.AddLiteDBOutbox(directory.FullName);
                else builder.AddInMemoryOutbox();
            }
            await using var provider = services.BuildServiceProvider();
            var bots = provider.GetRequiredService<TelegamiBotsManager>();
            var outbox = bots.Get("first").Outbox;
            var bytes = new byte[600_000];
            Random.Shared.NextBytes(bytes);
            var local = Path.Combine(directory.FullName, "report.dat");
            await File.WriteAllBytesAsync(local, bytes, Ct);
            var fileId = await outbox.EnqueueAsync(OutboxMessage.DocumentFromFile(123, local), Ct);
            File.Delete(local);
            Guid streamId;
            using (var stream = new MemoryStream(bytes))
                streamId = await outbox.EnqueueAsync(new(456) { Kind = OutboxMessageKind.Photo,
                    Attachment = InputFile.FromStream(stream, "report.jpg") }, Ct);
            var store = provider.GetRequiredKeyedService<IMessageOutboxStore>("first");
            foreach (var id in new[] { fileId, streamId })
            {
                Assert.Null(await bots.Get("second").Outbox.GetStatusAsync(id, Ct));
                using var buffer = new MemoryStream();
                using var copy = await store.OpenAttachmentAsync(id, Ct);
                await copy.CopyToAsync(buffer, Ct);
                Assert.Equal(bytes, buffer.ToArray());
            }
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task ReopenRecoversPauseRetriesInterruptedSendsAndPartialUploads()
    {
        var path = NewPath();
        var now = DateTimeOffset.UtcNow;
        var due = now.AddMinutes(2);
        var retry = Guid.NewGuid();
        var issued = Guid.NewGuid();
        var unissued = Guid.NewGuid();
        var partial = Guid.NewGuid();
        try
        {
            using (var writer = new LiteDBOutboxStore(path))
            {
                using var attachment = new MemoryStream([4, 5, 6]);
                var content = OutboxContent.Snapshot(new(1, "retry") { Kind = OutboxMessageKind.Document,
                    Attachment = InputFile.FromStream(attachment, "retry.dat") });
                await writer.EnqueueAsync(retry, content, attachment, Ct);
                await writer.EnqueueAsync(issued, Text(2, "issued"), null, Ct);
                await writer.EnqueueAsync(unissued, Text(3, "reserved"), null, Ct);
                var attempt = (await writer.ReserveAsync(1, now, Ct)).Attempt!;
                await writer.SaveAsync(attempt.Status with { State = OutboxState.Pending, NextAttemptAt = due }, due, Ct);
                attempt = (await writer.ReserveAsync(2, now, Ct)).Attempt!;
                await writer.SaveAsync(attempt.Status with { State = OutboxState.Sending }, null, Ct);
                await writer.ReserveAsync(3, now, Ct);
            }
            // Reproduce the on-disk boundary after chunk commits and before file metadata publication.
            using (var raw = new LiteDatabase(path))
            {
                raw.GetCollection("attachmentCleanup").Insert(new BsonDocument { ["_id"] = partial });
                using var bytes = new MemoryStream(new byte[600_000]);
                raw.FileStorage.Upload(partial.ToString("N"), "partial.bin", bytes);
                raw.GetCollection("_files").Delete(partial.ToString("N"));
                Assert.True(raw.GetCollection("_chunks").Count() > 0);
            }
            using (var reopened = new LiteDBOutboxStore(path))
            {
                var recovery = await reopened.RecoverAsync(Ct);
                Assert.Equal(due, recovery.PausedUntil);
                Assert.Equal(new long[] { 1, 3 }, recovery.PendingChats.Order());
                Assert.Equal(OutboxState.Unknown, Assert.Single(recovery.Interrupted).State);
                Assert.Equal(OutboxState.Unknown, (await reopened.GetStatusAsync(issued, Ct))!.State);
                Assert.Equal(OutboxState.Pending, (await reopened.GetStatusAsync(unissued, Ct))!.State);
                Assert.Equal(due, (await reopened.ReserveAsync(1, now, Ct)).RetryAt);
                Assert.Null(await reopened.GetStatusAsync(partial, Ct));
                using (var upload = await reopened.OpenAttachmentAsync(retry, Ct))
                {
                    using var bytes = new MemoryStream();
                    await upload.CopyToAsync(bytes, Ct);
                    Assert.Equal(new byte[] { 4, 5, 6 }, bytes.ToArray());
                }
                var restored = (await reopened.ReserveAsync(1, due, Ct)).Attempt!.Status;
                await reopened.SaveAsync(restored with { State = OutboxState.Sent, TelegramMessageId = 42 }, null, Ct);
            }
            using var inspect = new LiteDatabase(path);
            Assert.Equal(0, inspect.GetCollection("_chunks").Count());
            Assert.Equal(0, inspect.GetCollection("attachmentCleanup").Count());
        }
        finally { File.Delete(path); }
    }
}
