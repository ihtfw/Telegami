using System.Text.Json;

namespace Telegami.Sessions;

/// <summary>Serializes storage reads and writes within a provider instance and retries updates when the stored session has changed.</summary>
public abstract class ReaderWriterLockTelegamiSessionsProvider : ITelegamiSessionsProvider
{
    private readonly SemaphoreSlim _storageLock = new(1, 1);

    /// <summary>Reads the stored session while the provider holds its storage lock.</summary>
    /// <returns>A task whose result is the stored session, or null if the key is absent.</returns>
    protected abstract Task<TelegamiSession?> InternalGetAsync(TelegamiSessionKey key);

    /// <summary>Inserts or replaces the session while the provider holds its storage lock.</summary>
    protected abstract Task InternalSetAsync(TelegamiSessionKey key, TelegamiSession session);

    /// <inheritdoc/>
    public async Task<TelegamiSession?> GetAsync(TelegamiSessionKey key)
    {
        await _storageLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return await InternalGetAsync(key).ConfigureAwait(false);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task SetAsync(TelegamiSessionKey key, TelegamiSession session)
    {
        await _storageLock.WaitAsync().ConfigureAwait(false);
        try
        {
            session.RefreshConcurrencyToken();
            await InternalSetAsync(key, session).ConfigureAwait(false);
        }
        finally
        {
            _storageLock.Release();
        }
    }

    /// <inheritdoc/>
    public async Task UpdateAsync<TState>(TelegamiSessionKey key, Func<TelegamiSession, TState, Task> updateTask,
        TState state)
    {
        var session = await GetAsync(key) ?? new TelegamiSession();

        while (true)
        {
            var prevToken = session.ConcurrencyToken;
            await updateTask(session, state);

            await _storageLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var current = await InternalGetAsync(key).ConfigureAwait(false) ?? new TelegamiSession();
                if (current.ConcurrencyToken == prevToken)
                {
                    session.RefreshConcurrencyToken();
                    await InternalSetAsync(key, session).ConfigureAwait(false);
                    return;
                }

                // let's try again with new session
                session = current;
            }
            finally
            {
                _storageLock.Release();
            }
        }
    }

    /// <inheritdoc/>
    public Task UpdateAsync(TelegamiSessionKey key, Func<TelegamiSession, Task> updateTask)
    {
        return UpdateAsync(key, (s, h) => h(s), updateTask);
    }

    /// <inheritdoc/>
    public Task UpdateAsync(TelegamiSessionKey key, Action<TelegamiSession> updateAction)
    {
        return UpdateAsync(key, (s, h) => h(s), updateAction);
    }

    /// <inheritdoc/>
    public Task UpdateAsync<TState>(TelegamiSessionKey key, Action<TelegamiSession, TState> updateAction, TState state)
    {
        return UpdateAsync(key, (session, value) =>
        {
            updateAction(session, value);
            return Task.CompletedTask;
        }, state);
    }

}

/// <summary>Stores sessions in memory for the lifetime of the provider instance.</summary>
public class InMemoryTelegamiSessionsProvider : ReaderWriterLockTelegamiSessionsProvider
{
    private readonly Dictionary<TelegamiSessionKey, string> _sessions = new();

    private TelegamiSession? InternalGet(TelegamiSessionKey key)
    {
        if (_sessions.TryGetValue(key, out var json))
        {
            var jsonSession = JsonSerializer.Deserialize<TelegamiSession>(json);
            if (jsonSession == null)
            {
                return null;
            }

            return jsonSession;
        }

        return null;
    }

    /// <inheritdoc/>
    protected override Task<TelegamiSession?> InternalGetAsync(TelegamiSessionKey key)
    {
        return Task.FromResult(InternalGet(key));
    }

    /// <inheritdoc/>
    protected override Task InternalSetAsync(TelegamiSessionKey key, TelegamiSession session)
    {
        _sessions[key] = JsonSerializer.Serialize(session);
        return Task.CompletedTask;
    }
}
