using Telegami.MessageHandlers;

namespace Telegami.Middlewares;

/// <summary>Determines which updates a delegate handles and how the dispatcher invokes it.</summary>
public interface IMessageHandler
{
    /// <summary>Checks whether this handler accepts the current update.</summary>
    /// <param name="ctx">The update context to match.</param>
    /// <returns>True if the handler accepts the update.</returns>
    bool CanHandle(MessageContext ctx);
    /// <summary>Asynchronously checks whether this handler accepts the current update.</summary>
    /// <param name="ctx">The update context to match.</param>
    /// <returns>A task whose result is true if the handler accepts the update.</returns>
    Task<bool> CanHandleAsync(MessageContext ctx);
    /// <summary>Gets the delegate to invoke for a matching update.</summary>
    Delegate Handler { get; }
    /// <summary>Gets the priority and handling options used by the dispatcher.</summary>
    MessageHandlerOptions Options { get; }
}