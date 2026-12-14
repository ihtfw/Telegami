namespace Telegami.Scenes;

/// <summary>
/// Declare this attribute on main Scene class, to auto register SubScenes.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class SubSceneAttribute : Attribute
{
    /// <summary>Registers a child scene under the name resolved from its type.</summary>
    /// <param name="type">The child scene type, which must implement <see cref="IScene"/>.</param>
    public SubSceneAttribute(Type type) : this(SceneAttribute.ResolveSceneName(type), type)
    {

    }

    /// <summary>Registers a child scene under an explicit name.</summary>
    /// <param name="name">The name used to enter the child scene.</param>
    /// <param name="type">The child scene type, which must implement <see cref="IScene"/>.</param>
    public SubSceneAttribute(string name, Type type)
    {
        Name = name;
        Type = type;

        if (!typeof(IScene).IsAssignableFrom(type))
            throw new ArgumentException($"Type {type} must implement {nameof(IScene)}");
    }

    /// <summary>Gets the registration name of the child scene.</summary>
    public string Name { get; }
    /// <summary>Gets the type that implements the child scene.</summary>
    public Type Type { get; }
}