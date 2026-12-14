namespace Telegami;

/// <summary>Processes a message context as a step in the middleware pipeline.</summary>
/// <param name="context">The context for the current update.</param>
/// <returns>A task that completes when the pipeline step finishes.</returns>
public delegate Task MessageContextDelegate(MessageContext context);