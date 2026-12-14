using Telegami.MessageHandlers;
using Telegami.Middlewares;

namespace Telegami.Scenes;

/// <summary>Runs an ordered sequence of stage handlers and tracks the active stage in the session.</summary>
/// <remarks>Entering the wizard runs its first stage. Subsequent updates run the selected stage. Selecting an index outside the sequence causes the wizard to leave when it next dispatches a stage.</remarks>
public class WizardScene : Scene
{
    private readonly List<IMessageHandler> _stages = new();
    private readonly Dictionary<string, int> _stageNameToIndex = new();
    
    /// <summary>Legacy constructor for creating a wizard. Use the overload that takes only stages.</summary>
    /// <param name="name">The former wizard name. Use <see cref="SceneAttribute"/> to specify a custom name.</param>
    /// <param name="stages">The initial stage handlers, in execution order.</param>
    [Obsolete("Name is not needed anymore for WizardScene! Just use ctor without name!", true)]
    // ReSharper disable once UnusedParameter.Local
    public WizardScene(string name, params Delegate[] stages) : this(stages)
    {
    }

    /// <summary>Creates a wizard with the supplied stage handlers in order.</summary>
    /// <param name="stages">The initial stages, starting at index zero.</param>
    public WizardScene(params Delegate[] stages)
    {
        foreach (var stage in stages)
        {
            Add(stage);
        }

        this.On(async (MessageContext ctx, WizardContext wCtx) =>
        {
            var messageHandler = _stages.ElementAtOrDefault(wCtx.Index);
            if (messageHandler == null)
            {
                await ctx.LeaveSceneAsync();
                return;
            }

            await MessageHandlerUtils.InvokeAsync(ctx, messageHandler);
        }, MessageHandlerOptions.LowPriority);

        Enter(async (MessageContext ctx, WizardContext wCtx) =>
        {
            wCtx.Set(0);

            var messageHandler = _stages.ElementAtOrDefault(wCtx.Index);
            if (messageHandler == null)
            {
                await ctx.LeaveSceneAsync();
                return;
            }

            await MessageHandlerUtils.InvokeAsync(ctx, messageHandler);
        });

        ReEnter(async (MessageContext ctx, WizardContext wCtx) =>
        {
            var messageHandler = _stages.ElementAtOrDefault(wCtx.Index);
            if (messageHandler == null)
            {
                await ctx.LeaveSceneAsync();
                return;
            }

            await MessageHandlerUtils.InvokeAsync(ctx, messageHandler);
        });
    }

    /// <summary>Appends a wizard stage with typed session state.</summary>
    /// <typeparam name="TState">The session state type used by the stage.</typeparam>
    /// <param name="stage">The handler that receives the update and the stateful wizard context.</param>
    /// <param name="stageName">An optional name for selecting this stage with <see cref="WizardContext.Set(string)"/>.</param>
    /// <returns>This wizard.</returns>
    public WizardScene Add<TState>(Func<MessageContext, WizardContext<TState>, Task> stage, string? stageName = null) where TState : class, new()
    {
        AddState(stage, stageName);
        return this;
    }

    /// <summary>Appends a wizard stage with access to stage navigation.</summary>
    /// <param name="stage">The handler that receives the update and wizard context.</param>
    /// <param name="stageName">An optional name for selecting this stage with <see cref="WizardContext.Set(string)"/>.</param>
    /// <returns>This wizard.</returns>
    public WizardScene Add(Func<MessageContext, WizardContext, Task> stage, string? stageName = null)
    {
        AddState(stage, stageName);
        return this;
    }

    /// <summary>Appends a wizard stage that receives the message context.</summary>
    /// <param name="stage">The handler for this stage.</param>
    /// <param name="stageName">An optional name for selecting this stage with <see cref="WizardContext.Set(string)"/>.</param>
    /// <returns>This wizard.</returns>
    public WizardScene Add(Func<MessageContext, Task> stage, string? stageName = null)
    {
        AddState(stage, stageName);
        return this;
    }

    /// <summary>Appends a wizard stage backed by the supplied delegate.</summary>
    /// <param name="stage">The delegate to invoke for this stage.</param>
    /// <param name="stageName">An optional name for selecting this stage with <see cref="WizardContext.Set(string)"/>.</param>
    /// <returns>This wizard.</returns>
    public WizardScene Add(Delegate stage, string? stageName = null)
    {
        AddState(stage, stageName);
        return this;
    }

    private void AddState(Delegate stage, string? stageName)
    {
        if (!string.IsNullOrWhiteSpace(stageName))
        {
            _stageNameToIndex[stageName] = _stages.Count;
        }
        _stages.Add(new DelegateMessageHandler(stage));
    }

    /// <summary>Looks up a registered stage by name.</summary>
    /// <param name="stageName">The name supplied when adding the stage.</param>
    /// <returns>The zero-based index of the stage, or -1 if the name is unknown.</returns>
    public int GetIndex(string stageName)
    {
        if (_stageNameToIndex.TryGetValue(stageName, out var index))
        {
            return index;
        }

        return -1;
    }
}