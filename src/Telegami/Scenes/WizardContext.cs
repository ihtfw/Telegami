using Telegami.Sessions;

namespace Telegami.Scenes;

/// <summary>Provides stage navigation and session-backed state to a wizard handler.</summary>
/// <typeparam name="TState">The type used to store and retrieve state in the session.</typeparam>
public sealed class WizardContext<TState> : WizardContext, IHaveInvokeAfterEffect where TState : class, new()
{
    /// <summary>Gets the state loaded from the session for this handler.</summary>
    public TState State { get; }

    internal WizardContext(MessageContext ctx) : base(ctx)
    {
        State = ctx.Session.Get<TState>();
    }

    /// <summary>Writes the current state to the session immediately.</summary>
    public void StateChanged()
    {
        Ctx.Session.Set(State);
    }

    /// <summary>Writes the current state to the session after the handler finishes if a scene is still active.</summary>
    public Task InvokeAfterEffectAsync()
    {
        if (Ctx.Session.Scenes.Any())
        {
            Ctx.Session.Set(State);
        }

        return Task.CompletedTask;
    }
}