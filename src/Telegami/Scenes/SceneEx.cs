namespace Telegami.Scenes;

/// <summary>Provides fluent methods for configuring scene lifecycle callbacks and message cleanup.</summary>
public static class SceneEx
{
    /// <summary>Registers an asynchronous callback to run when the scene is left.</summary>
    /// <typeparam name="T">The concrete scene type.</typeparam>
    /// <param name="scene">The scene to configure.</param>
    /// <param name="func">The callback to invoke.</param>
    /// <returns>The supplied scene.</returns>
    public static T Leave<T>(this T scene, Func<Task> func) where T : IScene
    {
        // ReSharper disable once RedundantCast
        scene.Leave((Delegate)func);
        return scene;
    }

    /// <summary>Registers an asynchronous leave callback that receives the current message context.</summary>
    /// <typeparam name="T">The concrete scene type.</typeparam>
    /// <param name="scene">The scene to configure.</param>
    /// <param name="func">The callback to invoke with the context of the update.</param>
    /// <returns>The supplied scene.</returns>
    public static T Leave<T>(this T scene, Func<MessageContext, Task> func) where T : IScene
    {
        // ReSharper disable once RedundantCast
        scene.Leave((Delegate)func);
        return scene;
    }

    /// <summary>
    /// Invoked on Scene Enter via EnterSceneAsync() method
    /// </summary>
    /// <param name="scene"></param>
    /// <param name="handler"></param>
    public static T Enter<T>(this T scene, Func<Task> handler) where T : IScene
    {
        // ReSharper disable once RedundantCast
        scene.Enter((Delegate)handler);
        return scene;
    }

    /// <summary>
    /// Invoked on Scene Enter via EnterSceneAsync() method
    /// </summary>
    /// <param name="scene"></param>
    /// <param name="handler"></param>
    public static T Enter<T>(this T scene, Func<MessageContext, Task> handler) where T : IScene
    {
        // ReSharper disable once RedundantCast
        scene.Enter((Delegate)handler);
        return scene;
    }

    /// <summary>
    /// Invoked after returning back from sub scene
    /// </summary>
    /// <param name="scene"></param>
    /// <param name="handler"></param>
    public static T ReEnter<T>(this T scene, Func<Task> handler) where T : IScene
    {
        // ReSharper disable once RedundantCast
        scene.ReEnter((Delegate)handler);
        return scene;
    }

    /// <summary>
    /// Invoked after returning back from sub scene
    /// </summary>
    /// <param name="scene"></param>
    /// <param name="handler"></param>
    public static T ReEnter<T>(this T scene, Func<MessageContext, Task> handler) where T : IScene
    {
        // ReSharper disable once RedundantCast
        scene.ReEnter((Delegate)handler);
        return scene;
    }

    /// <summary>Registers a leave callback that attempts to delete the scene’s tracked bot and user messages.</summary>
    /// <typeparam name="T">The concrete scene type.</typeparam>
    /// <param name="scene">The scene to configure.</param>
    /// <returns>The supplied scene.</returns>
    public static T DeleteMessagesOnLeave<T>(this T scene) where T : IScene
    {
        scene.Leave(ctx => ctx.DeleteSceneMessagesAsync());
        return scene;
    }
}