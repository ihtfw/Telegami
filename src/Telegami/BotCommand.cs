namespace Telegami
{
    /// <summary>Represents a slash command parsed from Telegram message text.</summary>
    public class BotCommand
    {
        /// <summary>Gets the command name without leading slashes or the bot username.</summary>
        public string Command { get; }
        /// <summary>Gets the username following the @ sign, or an empty string if none was supplied.</summary>
        public string BotName { get; }
        /// <summary>Gets the text after the first space, or an empty string if the command has no arguments.</summary>
        public string Arguments { get; }

        private BotCommand(string command, string botName, string arguments)
        {
            Command = command;
            BotName = botName;
            Arguments = arguments;
        }

        /// <summary>Attempts to parse a slash command with an optional bot username and arguments.</summary>
        /// <param name="text">The incoming message text.</param>
        /// <param name="botCommand">The parsed command on success, or <see langword="null"/> on failure.</param>
        /// <returns><see langword="true"/> if the text starts with a slash and contains a command name.</returns>
        public static bool TryParse(string? text, out BotCommand botCommand)
        {
            botCommand = null!;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            if (!text.StartsWith("/"))
            {
                return false;
            }

            var parts = text.Split(new[] { ' ' }, 2);
            var command = parts[0].TrimStart('/');
            var arguments = parts.Length > 1 ? parts[1] : string.Empty;
            if (string.IsNullOrWhiteSpace(command))
            {
                return false;
            }

            var commandParts = command.Split(new[] { '@' }, 2);
            var commandName = commandParts[0];
            var botName = commandParts.Length > 1 ? commandParts[1] : string.Empty;

            if (string.IsNullOrWhiteSpace(commandName))
            {
                return false;
            }

            botCommand = new BotCommand(commandName, botName, arguments);
            return true;
        }
    }
}
