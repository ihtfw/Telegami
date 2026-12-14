using Telegami.Middlewares;

namespace Telegami.MessageHandlers;

/// <summary>Invokes the supplied delegate for any message context.</summary>
public class DelegateMessageHandler : IMessageHandler
{
    /// <summary>Creates a delegate handler that matches every update.</summary>
    /// <param name="handler">The delegate to invoke for a matching update.</param>
    /// <param name="options">The dispatch options, or null to use the defaults.</param>
    public DelegateMessageHandler(Delegate handler, MessageHandlerOptions? options = null)
    {
        Handler = handler;
        Options = options ?? MessageHandlerOptions.Default;
    }

    /// <inheritdoc/>
    public bool CanHandle(MessageContext ctx)
    {
        return true;
    }

    /// <inheritdoc/>
    public Task<bool> CanHandleAsync(MessageContext ctx)
    {
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Delegate Handler { get; }
    /// <inheritdoc/>
    public MessageHandlerOptions Options { get; }
}