namespace Telegami.Commands
{
    /// <summary>Handles a bot command using services from the current update’s scope.</summary>
    public interface ITelegamiCommandHandler
    {
        /// <summary>Processes the command in the current update.</summary>
        /// <param name="ctx">The context containing the parsed command and its arguments.</param>
        Task HandleAsync(MessageContext ctx);
    }
}
