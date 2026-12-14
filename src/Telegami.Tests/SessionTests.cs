using Telegami.Sessions;
using Telegami.Sessions.LiteDB;

namespace Telegami.Tests;

public class SessionTests
{
    private static readonly TelegamiSessionKey Key = new(-42, 3, 10);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoreKeepsKeysIsolatedAndUpdatesSceneState(bool useLiteDb)
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegami-{Guid.NewGuid():N}.db");
        try
        {
            using var database = useLiteDb ? OpenDatabase(path) : null;
            ITelegamiSessionsProvider store = database is null ? new InMemoryTelegamiSessionsProvider() : database;
            Assert.Null(await store.GetAsync(Key));
            await store.SetAsync(Key, new TelegamiSession { Scenes = { new TelegamiSessionScene { Name = "order" } } });
            await store.UpdateAsync(Key, (session, index) => { session.Scenes[0].StageIndex = index; }, 2);
            Assert.Equal(2, (await store.GetAsync(Key))!.CurrentScene()!.StageIndex);
            Assert.Null(await store.GetAsync(Key with { UserId = 11 }));
            Assert.Null(await store.GetAsync(Key with { ChatId = 12 }));
            Assert.Null(await store.GetAsync(Key with { ThreadId = null }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LiteDbReopensSavedSession()
    {
        var path = Path.Combine(Path.GetTempPath(), $"telegami-{Guid.NewGuid():N}.db");
        try
        {
            using (var writer = OpenDatabase(path))
                await writer.UpdateAsync(Key, s => s.Set("address", "Main St"));
            using var reader = OpenDatabase(path);
            Assert.Equal("Main St", (await reader.GetAsync(Key))?.GetOrDefault("address"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static LiteDBTelegamiSessionsProvider OpenDatabase(string path) =>
        new(new LiteDBTelegamiSessionsProviderConfig { ConnectionString = new LiteDB.ConnectionString { Filename = path } });

    [Fact]
    public async Task UpdateRetriesAgainstLatestSessionWhenAnotherWriterWins()
    {
        var store = new InMemoryTelegamiSessionsProvider();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = 0;
        var token = TestContext.Current.CancellationToken;
        var pending = store.UpdateAsync(Key, async s =>
        {
            if (++attempts == 1)
            {
                entered.SetResult();
                await resume.Task.WaitAsync(Timeout, token);
            }
            s.Set("first", "done");
        });
        try
        {
            await entered.Task.WaitAsync(Timeout, token);
            await store.UpdateAsync(Key, s => s.Set("second", "done")).WaitAsync(Timeout, token);
        }
        finally
        {
            resume.TrySetResult();
        }
        await pending.WaitAsync(Timeout, token);
        var saved = await store.GetAsync(Key);
        Assert.Equal(2, attempts);
        Assert.Equal("done", saved?.GetOrDefault("first"));
        Assert.Equal("done", saved?.GetOrDefault("second"));
    }

    private sealed class PausingStore : InMemoryTelegamiSessionsProvider
    {
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool FailWrite { get; set; }

        protected override async Task<TelegamiSession?> InternalGetAsync(TelegamiSessionKey key)
        {
            await Resume.Task.ConfigureAwait(false);
            return await base.InternalGetAsync(key);
        }

        protected override Task InternalSetAsync(TelegamiSessionKey key, TelegamiSession session) =>
            FailWrite ? Task.FromException(new IOException("Write failed")) : base.InternalSetAsync(key, session);
    }

    [Fact]
    public async Task StoreReleasesLockAfterThreadSwitchAndFailedWrite()
    {
        var store = new PausingStore();
        var token = TestContext.Current.CancellationToken;
        // The acquiring thread finishes before the read is allowed to resume.
        var pendingRead = await Task.Factory.StartNew(() => store.GetAsync(Key), token,
            TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(Timeout, token);
        store.Resume.SetResult();
        Assert.Null(await pendingRead.WaitAsync(Timeout, token));

        store.FailWrite = true;
        await Assert.ThrowsAsync<IOException>(() => store.SetAsync(Key, new TelegamiSession()).WaitAsync(Timeout, token));
        store.FailWrite = false;
        await store.SetAsync(Key, new TelegamiSession()).WaitAsync(Timeout, token);
        Assert.NotNull(await store.GetAsync(Key).WaitAsync(Timeout, token));
    }
}
