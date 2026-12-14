namespace Telegami.Middlewares;

/// <summary>Processes updates as part of the bot’s middleware pipeline.</summary>
public interface ITelegamiMiddleware
{
    /// <summary>Processes the current update and can pass it on to the rest of the pipeline.</summary>
    /// <param name="ctx">The context for the incoming update.</param>
    /// <param name="next">The delegate to call to continue processing the update.</param>
    /// <returns>A task that completes when this middleware finishes processing the update.</returns>
    Task InvokeAsync(MessageContext ctx, MessageContextDelegate next);
}