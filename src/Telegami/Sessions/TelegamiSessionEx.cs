using System.Text.Json;

namespace Telegami.Sessions;

/// <summary>Provides access to session values, typed state, and the active scene name.</summary>
public static class TelegamiSessionEx
{
    internal static void DropCurrentScene(this TelegamiSession telegamiSession)
    {
        if (telegamiSession.Scenes.Count < 2)
        {
            telegamiSession.Scenes.Clear();
            return;
        }

        telegamiSession.Scenes.RemoveAt(telegamiSession.Scenes.Count - 1);
    }

    /// <summary>Gets the name of the active scene, or null if the session has no scenes.</summary>
    public static string? CurrentSceneName(this TelegamiSession telegamiSession)
    {
        if (telegamiSession.Scenes.Count == 0)
        {
            return null;
        }

        return telegamiSession.Scenes[^1].Name;
    }

    /// <summary>Looks up the raw string stored under a key.</summary>
    /// <returns>The stored string, or null if the key is absent.</returns>
    public static string? GetOrDefault(this TelegamiSession telegamiSession, string key)
    {
        return telegamiSession.KeyValues.GetValueOrDefault(key);
    }

    /// <summary>Stores a string directly or serializes another value as JSON under the specified key.</summary>
    /// <typeparam name="T">The type of the session value.</typeparam>
    /// <param name="telegamiSession">The session containing the value.</param>
    /// <param name="key">The key under which the value is stored.</param>
    /// <param name="value">The value to store.</param>
    public static void Set<T>(this TelegamiSession telegamiSession, string key, T value) where T : class
    {
        if (value is string strValue)
        {
            telegamiSession.KeyValues[key] = strValue;
            return;
        }

        var json = JsonSerializer.Serialize(value);
        telegamiSession.KeyValues[key] = json;
    }

    /// <summary>Stores a value under a key derived from its type name.</summary>
    /// <typeparam name="T">The type that determines the storage key.</typeparam>
    /// <param name="telegamiSession">The session containing the value.</param>
    /// <param name="value">The value to store.</param>
    public static void Set<T>(this TelegamiSession telegamiSession, T value) where T : class
    {
        var key = typeof(T).FullName ?? typeof(T).Name;
        Set(telegamiSession, key, value);
    }

    /// <summary>Reads a value using its type name as the session key.</summary>
    /// <typeparam name="T">The type to read and use for the key.</typeparam>
    /// <returns>The stored value, or null if the key is absent or contains JSON null.</returns>
    public static T? GetOrDefault<T>(this TelegamiSession telegamiSession) where T : class
    {
        var key = typeof(T).FullName ?? typeof(T).Name;
        return telegamiSession.GetOrDefault<T>(key);
    }

    /// <summary>
    /// Helper method to update state in session, that will get, update and set it back to session
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="telegamiSession"></param>
    /// <param name="updateStateAction"></param>
    /// <returns></returns>
    public static T Update<T>(this TelegamiSession telegamiSession, Action<T> updateStateAction)
        where T : class, new()
    {
        var state = telegamiSession.Get<T>();
        updateStateAction(state);
        telegamiSession.Set(state);

        return state;
    }

    /// <summary>Gets the value keyed by its type name, creating and storing a new instance when the lookup returns null.</summary>
    /// <typeparam name="T">The type used for the storage key and the new instance.</typeparam>
    public static T Get<T>(this TelegamiSession telegamiSession) where T : class, new()
    {
        var key = typeof(T).FullName ?? typeof(T).Name;
        return telegamiSession.Get<T>(key);
    }

    /// <summary>Gets the value for a key, creating and storing a new instance when the lookup returns null.</summary>
    /// <typeparam name="T">The type to read or create.</typeparam>
    /// <param name="telegamiSession">The session containing the value.</param>
    /// <param name="key">The key under which the value is stored.</param>
    public static T Get<T>(this TelegamiSession telegamiSession, string key) where T : class, new()
    {
        var value = telegamiSession.GetOrDefault<T>(key);
        if (value == null)
        {
            value = new T();
            telegamiSession.Set(key, value);
        }

        return value;
    }

    /// <summary>Reads a stored string directly or deserializes a value of another type from JSON.</summary>
    /// <typeparam name="T">The type of the session value.</typeparam>
    /// <param name="telegamiSession">The session containing the value.</param>
    /// <param name="key">The key under which the value is stored.</param>
    /// <returns>The stored value, or null if the key is absent or deserialization returns null.</returns>
    public static T? GetOrDefault<T>(this TelegamiSession telegamiSession, string key) where T : class
    {
        if (!telegamiSession.KeyValues.TryGetValue(key, out var value))
        {
            return null;
        }

        if (typeof(T) == typeof(string))
        {
            return value as T;
        }

        return JsonSerializer.Deserialize<T>(value);
    }


    /// <summary>Stores a string under the specified key, replacing any previous value.</summary>
    public static void Set(this TelegamiSession telegamiSession, string key, string value)
    {
        telegamiSession.KeyValues[key] = value;
    }
}