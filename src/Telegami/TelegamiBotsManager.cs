namespace Telegami;

/// <summary>Looks up registered bots by key and starts them receiving updates.</summary>
public class TelegamiBotsManager
{
    private readonly Dictionary<string, TelegamiBot> _nameToBot = new();

    /// <summary>Creates a manager for the supplied bots.</summary>
    /// <param name="bots">The bots to manage. Each must have a unique key.</param>
    public TelegamiBotsManager(IEnumerable<TelegamiBot> bots)
    {
        foreach (var bot in bots)
        {
            _nameToBot.Add(bot.Key, bot);
        }
    }

    /// <summary>Returns the bot with the given registration key.</summary>
    /// <param name="name">The bot key. Defaults to <see cref="TelegamiBot.DefaultKey"/>.</param>
    /// <exception cref="ArgumentException">No bot is registered with the supplied key.</exception>
    public TelegamiBot Get(string name = TelegamiBot.DefaultKey)
    {
        if (_nameToBot.TryGetValue(name, out var bot))
        {
            return bot;
        }

        throw new ArgumentException($"Bot with name '{name}' not found.");
    }

    /// <summary>Starts each registered bot receiving updates.</summary>
    /// <returns>A task that completes after all bots have started.</returns>
    public async Task LaunchAsync()
    {
        foreach (var bot in _nameToBot.Values)
        {
            await bot.LaunchAsync();
        }
    }
}