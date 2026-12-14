namespace Telegami.Sessions;

/// <summary>Loads, saves, and updates sessions identified by chat, thread, and user.</summary>
public interface ITelegamiSessionsProvider
{
    /// <summary>Loads the session associated with a key.</summary>
    /// <param name="key">The session to look up.</param>
    /// <returns>A task whose result is the stored session, or null if none exists.</returns>
    Task<TelegamiSession?> GetAsync(TelegamiSessionKey key);

    /// <summary>
    /// Will ignore concurrency! Use it on your own risk!
    /// </summary>
    /// <param name="key"></param>
    /// <param name="session"></param>
    /// <returns></returns>
    Task SetAsync(TelegamiSessionKey key, TelegamiSession session);

    /// <summary>
    /// Will auto handle concurrency
    /// </summary>
    /// <param name="key"></param>
    /// <param name="updateTask"></param>
    /// <returns></returns>
    Task UpdateAsync(TelegamiSessionKey key, Func<TelegamiSession, Task> updateTask);

    /// <summary>Updates or creates a session using the supplied state, retrying concurrent changes.</summary>
    /// <typeparam name="TState">The type of state passed to the update callback.</typeparam>
    /// <param name="key">The session to update.</param>
    /// <param name="updateTask">The callback that modifies the session. It may run more than once if another writer saves first.</param>
    /// <param name="state">The value to pass to the callback on each attempt.</param>
    /// <returns>A task that completes when the updated session is saved.</returns>
    Task UpdateAsync<TState>(TelegamiSessionKey key, Func<TelegamiSession, TState, Task> updateTask, TState state);

    /// <summary>
    /// Will auto handle concurrency
    /// </summary>
    /// <param name="key"></param>
    /// <param name="updateAction"></param>
    /// <returns></returns>
    Task UpdateAsync(TelegamiSessionKey key, Action<TelegamiSession> updateAction);

    /// <summary>Updates or creates a session using the supplied state, retrying concurrent changes.</summary>
    /// <typeparam name="TState">The type of state passed to the update callback.</typeparam>
    /// <param name="key">The session to update.</param>
    /// <param name="updateAction">The callback that modifies the session. It may run more than once if another writer saves first.</param>
    /// <param name="state">The value to pass to the callback on each attempt.</param>
    /// <returns>A task that completes when the updated session is saved.</returns>
    Task UpdateAsync<TState>(TelegamiSessionKey key, Action<TelegamiSession, TState> updateAction, TState state);
}