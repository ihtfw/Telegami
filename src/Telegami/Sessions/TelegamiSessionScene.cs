using Telegram.Bot.Types;

namespace Telegami.Sessions;

/// <summary>Tracks a scene’s position and messages while it is on the session’s scene stack.</summary>
public class TelegamiSessionScene
{
    /// <summary>Gets or sets the registration name of the scene.</summary>
    public required string Name { get; set; }
    /// <summary>Gets or sets the zero-based stage index for a wizard scene.</summary>
    public int StageIndex { get; set; }

    /// <summary>
    /// Messages that was sent by bot
    /// </summary>
    public HashSet<int>? BotMessageIds { get; set; }

    /// <summary>
    /// New messages that was sent by the user
    /// </summary>
    public HashSet<int>? UserMessageIds { get; set; }

    /// <summary>Returns the scene name and stage index separated by a space.</summary>
    public override string ToString()
    {
        return $"{Name} {StageIndex}";
    }

    /// <summary>Tracks messages sent by the bot in this scene.</summary>
    /// <returns>True if at least one message ID was newly added.</returns>
    public bool AddBotMessageIds(IEnumerable<Message> messages)
    {
        var any = false;
        foreach (var message in messages)
        {
            var current = AddBotMessageId(message);
            any = any || current;
        }

        return any;
    }

    /// <summary>Tracks a message sent by the bot in this scene.</summary>
    /// <returns>True if the ID was newly added.</returns>
    public bool AddBotMessageId(Message message) => AddBotMessageId(message.Id);
    /// <summary>Tracks a bot message by ID in this scene.</summary>
    /// <returns>True if the ID was newly added.</returns>
    public bool AddBotMessageId(int messageId)
    {
        if (BotMessageIds == null)
        {
            BotMessageIds = new HashSet<int>();
        }

        return BotMessageIds.Add(messageId);
    }

    /// <summary>Tracks a user message by ID in this scene.</summary>
    /// <returns>True if the ID was newly added.</returns>
    public bool AddUserMessageId(int messageId)
    {
        if (UserMessageIds == null)
        {
            UserMessageIds = new HashSet<int>();
        }

        return UserMessageIds.Add(messageId);
    }
}