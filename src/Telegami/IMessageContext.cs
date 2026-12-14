using Telegami.Scenes;

namespace Telegami;

/// <summary>Controls which stage of the active wizard processes an update.</summary>
public class WizardContext
{
    /// <summary>The message context for the current wizard stage.</summary>
    protected readonly MessageContext Ctx;

    internal WizardContext(MessageContext ctx)
    {
        Ctx = ctx;
    }

    /// <summary>Requests another pass through message handling for the same update using the selected stage.</summary>
    public void ForceExecute()
    {
        Ctx.IsRetry = true;
    }

    /// <summary>Advances the active scene’s stage index by one.</summary>
    public void Next()
    {
        var current = Ctx.Session.Scenes.LastOrDefault();
        if (current != null)
        {
            current.StageIndex++;
        }
    }

    /// <summary>Moves the active scene’s stage index back by one.</summary>
    public void Prev()
    {
        var current = Ctx.Session.Scenes.LastOrDefault();
        if (current != null)
        {
            current.StageIndex--;
        }
    }

    /// <summary>Selects a named stage in the current wizard.</summary>
    /// <param name="stageName">The registered stage name. An unknown name sets the index to -1.</param>
    public void Set(string stageName)
    {
        var current = Ctx.Session.Scenes.LastOrDefault();
        if (current != null)
        {
            if (Ctx.CurrentScene is WizardScene wizardScene)
            {
                current.StageIndex = wizardScene.GetIndex(stageName);
            }
            else
            {
                current.StageIndex = -1;
            }
        }
    }

    /// <summary>Sets the active scene’s stage to the specified zero-based index.</summary>
    public void Set(int index)
    {
        var current = Ctx.Session.Scenes.LastOrDefault();
        if (current != null)
        {
            current.StageIndex = index;
        }
    }

    /// <summary>Gets the active scene’s stage index, or zero when no scene is active.</summary>
    public int Index
    {
        get
        {
            var current = Ctx.Session.Scenes.LastOrDefault();
            if (current != null)
            {
                return current.StageIndex;
            }
            return 0;
        }
    }
}