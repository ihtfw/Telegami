using Telegami.Middlewares;

namespace Telegami.MessageHandlers;

/// <summary>Controls how a handler participates in message dispatch.</summary>
/// <param name="UserHandling">When true, the handler sets <see cref="MessageContext.IsHandled"/> to stop other matching handlers.</param>
/// <param name="PreventRemoveMarkup">When true, preserves the inline keyboard after the handler processes a callback.</param>
/// <param name="Priority">The dispatch order. Lower values run first.</param>
public record MessageHandlerOptions(bool UserHandling = false, bool PreventRemoveMarkup = false, int Priority = 100)
{
    /// <summary>Runs a handler at priority 10, ahead of the default priority.</summary>
    public static readonly MessageHandlerOptions HighPriority = new(Priority: 10);
    /// <summary>Runs a handler at priority 1000, after the default priority.</summary>
    public static readonly MessageHandlerOptions LowPriority = new(Priority: 1000);

    /// <summary>Uses priority 100 and lets the dispatcher mark the update handled and remove callback markup.</summary>
    public static readonly MessageHandlerOptions Default = new();

    /// <summary>
    /// Developer should set ctx.IsHandled manually
    /// </summary>
    public static readonly MessageHandlerOptions UserHandlingOptions = new(UserHandling: true);

    /// <summary>Preserves callback markup while using the default priority and automatic handling.</summary>
    public static readonly MessageHandlerOptions PreventRemoveMarkupOptions = new(PreventRemoveMarkup: true);
}

/// <summary>Provides a delegate and dispatch options for handlers that override the matching logic.</summary>
public class BaseMessageHandler : IMessageHandler
{
    /// <summary>Creates a handler with the supplied delegate and dispatch options.</summary>
    /// <param name="handler">The delegate to invoke for a matching update.</param>
    /// <param name="options">The dispatch options, or null to use the defaults.</param>
    public BaseMessageHandler(Delegate handler, MessageHandlerOptions? options = null)
    {
        Handler = handler;
        Options = options ?? MessageHandlerOptions.Default;
    }

    /// <inheritdoc/>
    /// <remarks>The base implementation returns false. Override this method to match updates synchronously.</remarks>
    public virtual bool CanHandle(MessageContext ctx)
    {
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>The base implementation uses the result of <see cref="CanHandle"/>.</remarks>
    public virtual Task<bool> CanHandleAsync(MessageContext ctx)
    {
        var result = CanHandle(ctx);
        return Task.FromResult(result);
    }

    /// <inheritdoc/>
    public Delegate Handler { get; }
    /// <inheritdoc/>
    public MessageHandlerOptions Options { get; }
}