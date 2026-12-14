using System.Reflection;

namespace Telegami.Scenes;

/// <summary>
/// This attribute can be used to set custom name for Scene. Type name will be used by default in other case.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class SceneAttribute : Attribute
{
    /// <summary>Specifies the name used to register and enter a scene.</summary>
    /// <param name="name">A nonempty scene name.</param>
    /// <exception cref="ArgumentException">The name is null, empty, or whitespace.</exception>
    public SceneAttribute(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Scene Name cannot be null or whitespace", nameof(name));

        Name = name;
    }

    /// <summary>Gets the custom name of the scene.</summary>
    public string Name { get; }

    /// <summary>Resolves the registration name for a scene type.</summary>
    /// <param name="type">The scene type to inspect.</param>
    /// <returns>The name from <see cref="SceneAttribute"/>, or the type’s simple name when the attribute is absent.</returns>
    public static string ResolveSceneName(Type type)
    {
        var attribute = type.GetCustomAttribute<SceneAttribute>();
        if (attribute != null)
        {
            return attribute.Name;
        }

        return type.Name;
    }
}