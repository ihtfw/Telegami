using Telegami.Extensions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Telegami.Sessions;

/// <summary>Identifies a user’s session within a chat and optional message thread.</summary>
/// <param name="ChatId">The Telegram chat ID.</param>
/// <param name="ThreadId">The message thread ID, or null outside a thread.</param>
/// <param name="UserId">The Telegram user ID, or zero when no sender is available.</param>
public record TelegamiSessionKey(long ChatId, int? ThreadId, long UserId)
{
    /// <summary>Creates the session key for the current update, using the user who pressed the button for callback queries.</summary>
    public static TelegamiSessionKey From(MessageContext ctx)
    {
        return From(ctx.Update, ctx.Message);
    }

    /// <summary>Creates a session key from a message’s chat, thread, and sender.</summary>
    public static TelegamiSessionKey From(Message message)
    {
        return new TelegamiSessionKey(message.Chat.Id, message.ResolveMessageThreadId(), message.From?.Id ?? 0);
    }

    /// <summary>Creates a session key from a callback query’s message and sender, falling back to the supplied message.</summary>
    /// <param name="update">The incoming Telegram update.</param>
    /// <param name="message">The message to use when the update has no callback query message.</param>
    public static TelegamiSessionKey From(Update update, Message message)
    {
        if (update.Type == UpdateType.CallbackQuery)
        {
            var msg = update.CallbackQuery?.Message;
            if (msg != null)
            {
                var messageThreadId = msg.ResolveMessageThreadId();
                return new TelegamiSessionKey(msg.Chat.Id, messageThreadId, update.CallbackQuery!.From.Id);
            }
        }

        return new TelegamiSessionKey(message.Chat.Id, message.ResolveMessageThreadId(), message.From?.Id ?? 0);
    }
}