using System.Diagnostics;

namespace Telegami.Sessions;

/// <summary>Holds stored values and the scene stack for one user in a chat and thread.</summary>
public sealed class TelegamiSession
{
    /// <summary>Gets or sets the version used to detect competing updates to the stored session.</summary>
    public long ConcurrencyToken { get; set; }

    /// <summary>Gets or sets the string values stored by key, including JSON for typed state.</summary>
    public Dictionary<string, string> KeyValues { get; set; } = new();

    /// <summary>
    /// This should be stack, but list is easier for serialization
    /// </summary>
    public List<TelegamiSessionScene> Scenes { get; set; } = new();

    /// <summary>Clears the stored values and scene stack.</summary>
    public void Reset()
    {
        KeyValues.Clear();
        Scenes.Clear();
    }

    /// <summary>
    /// Call this before save session to store, so we can resolve concurrency problems on update
    /// </summary>
    public void RefreshConcurrencyToken()
    {
        ConcurrencyToken = Stopwatch.GetTimestamp();
    }

    /// <summary>Gets the active scene at the top of the stack, or null if the stack is empty.</summary>
    public TelegamiSessionScene? CurrentScene()
    {
        return Scenes.LastOrDefault();
    }
}