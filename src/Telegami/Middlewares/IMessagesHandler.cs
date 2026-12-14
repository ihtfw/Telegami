using System.Text.RegularExpressions;
using Telegami.Commands;
using Telegami.MessageHandlers;
using Telegram.Bot.Types.Enums;

namespace Telegami.Middlewares;

/// <summary>Registers handlers for commands, messages, and callback queries on a bot or scene.</summary>
public interface IMessagesHandler
{
    internal IReadOnlyList<IMessageHandler> Handlers { get; }

    /// <summary>Registers a command handler resolved from the current update’s service scope.</summary>
    /// <typeparam name="TCommandHandler">The registered command handler type.</typeparam>
    /// <param name="command">The command name without the leading slash or bot username.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void Command<TCommandHandler>(string command, MessageHandlerOptions? options = null) where TCommandHandler : ITelegamiCommandHandler;
    /// <summary>Registers a delegate for a slash command.</summary>
    /// <param name="command">The command name without the leading slash or bot username.</param>
    /// <param name="handler">The delegate to invoke when the update matches.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void Command(string command, Delegate handler, MessageHandlerOptions? options = null);

    /// <summary>Registers a handler for messages containing the specified text, ignoring case.</summary>
    /// <param name="text">The substring to find in the message text.</param>
    /// <param name="handler">The delegate to invoke when the update matches.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void Hears(string text, Delegate handler, MessageHandlerOptions? options = null);

    /// <summary>Registers a handler for a Telegram message type.</summary>
    /// <param name="messageType">The type to match, or <see cref="MessageType.Unknown"/> to match any message type.</param>
    /// <param name="handler">The delegate to invoke when the update matches.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void On(MessageType messageType, Delegate handler, MessageHandlerOptions? options = null);

    /// <summary>Registers a handler for a Telegram update type.</summary>
    /// <param name="updateType">The type to match, or <see cref="UpdateType.Unknown"/> to match any update type.</param>
    /// <param name="handler">The delegate to invoke when the update matches.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void On(UpdateType updateType, Delegate handler, MessageHandlerOptions? options = null);

    /// <summary>Registers a handler for an exact, case-sensitive callback data value.</summary>
    /// <param name="match">The callback data sent by the inline button.</param>
    /// <param name="handler">The delegate to invoke when the update matches.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void CallbackQuery(string match, Delegate handler, MessageHandlerOptions? options = null);

    /// <summary>Registers a handler for callback data that matches a regular expression.</summary>
    /// <param name="match">The pattern applied to nonempty callback data.</param>
    /// <param name="handler">The delegate to invoke when the update matches.</param>
    /// <param name="options">Optional settings for priority, markup removal, and handling.</param>
    void CallbackQuery(Regex match, Delegate handler, MessageHandlerOptions? options = null);
}