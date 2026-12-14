using Telegami.Middlewares;

namespace Telegami.Scenes;

/// <summary>Groups update handlers and lifecycle callbacks for a conversation scene.</summary>
public interface IScene : IMessagesHandler
{
    internal IReadOnlyCollection<IMessageHandler> ReEnterHandlers { get; }
    internal IReadOnlyCollection<IMessageHandler> EnterHandlers { get; }
    internal IReadOnlyCollection<IMessageHandler> LeaveHandlers { get; }

    /// <summary>Registers a callback that runs before the scene is removed from the session.</summary>
    /// <param name="handler">The delegate to invoke when leaving the scene.</param>
    void Leave(Delegate handler);

    /// <summary>Registers a callback that runs when the bot enters the scene.</summary>
    /// <param name="handler">The delegate to invoke after the scene is added to the session.</param>
    void Enter(Delegate handler);

    /// <summary>Registers a callback that runs when the scene resumes after a subscene or is explicitly re-entered.</summary>
    /// <param name="handler">The delegate to invoke when resuming the scene.</param>
    void ReEnter(Delegate handler);
}