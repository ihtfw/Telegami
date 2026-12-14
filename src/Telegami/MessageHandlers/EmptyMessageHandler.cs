using Telegami.Middlewares;

namespace Telegami.MessageHandlers;

/// <summary>Matches any message context and runs an empty delegate.</summary>
public class EmptyMessageHandler : IMessageHandler
{
    /// <inheritdoc/>
    public MessageHandlerOptions Options { get; }
    /// <summary>The shared instance of the empty handler.</summary>
    public static readonly EmptyMessageHandler Instance = new();

    private EmptyMessageHandler(MessageHandlerOptions? options = null)
    {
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
    public Delegate Handler { get; } = () => { };
}