using Telegram.Bot.Types;

namespace Telegami.Extensions
{
    /// <summary>Extracts message, chat, and thread information from Telegram updates.</summary>
    public static class UpdateEx
    {
        /// <summary>Finds the message in an ordinary, edited, business, or callback query update.</summary>
        /// <returns>The associated message, or <see langword="null"/> if none is available.</returns>
        public static Message? ResolveMessage(this Update update)
        {
            return update.Message
                   ?? update.EditedMessage
                   ?? update.BusinessMessage
                   ?? update.EditedBusinessMessage
                   ?? update.CallbackQuery?.Message;
        }

        /// <summary>Gets the message thread ID, ignoring a reply target ID that Telegram reports as a thread ID.</summary>
        /// <returns>The thread ID, or <see langword="null"/> if no thread can be identified.</returns>
        public static int? ResolveMessageThreadId(this Message message)
        {
            var messageThreadId = message.MessageThreadId;
            if (!messageThreadId.HasValue)
            {
                return null;
            }
            // super strange behavior of Telegram API if there is no actual MessageThreadId and message is reply then original message id is set to MessageThreadId
            // https://github.com/xooniverse/televerse/issues/135
            if (message.ReplyToMessage != null
                && message.ReplyToMessage.Id == messageThreadId
                && message.ReplyToMessage.MessageThreadId != messageThreadId)
            {
                return null;
            }

            return message.MessageThreadId;
        }

        /// <summary>Resolves the chat ID from message, business connection, or callback query data.</summary>
        /// <returns>The chat ID, or <see langword="null"/> if the update has no supported chat information.</returns>
        public static long? ResolveChatId(this Update update)
        {
            return update.Message?.Chat.Id
                   ?? update.EditedMessage?.Chat.Id
                   ?? update.BusinessConnection?.UserChatId
                   ?? update.BusinessMessage?.Chat.Id
                   ?? update.EditedBusinessMessage?.Chat.Id
                   ?? update.CallbackQuery?.Message?.Chat.Id;
        }
    }
}