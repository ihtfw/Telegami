using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Telegami.Commands;
using Telegami.Middlewares;
using Telegami.Scenes;

namespace Telegami.Extensions;

/// <summary>Registers services used by a Telegami bot.</summary>
public class TelegamiBotBuilder
{
    /// <summary>Gets the application key that identifies the bot registration.</summary>
    public string Key { get; }
    /// <summary>Gets the service collection used to register commands, scenes, middleware, and session storage.</summary>
    public IServiceCollection ServiceCollection { get; }

    /// <summary>Creates a builder for the given bot key and service collection.</summary>
    public TelegamiBotBuilder(string key, IServiceCollection serviceCollection)
    {
        Key = key;
        ServiceCollection = serviceCollection;
    }

    /// <summary>
    /// Registers IScene
    /// </summary>
    /// <returns></returns>
    public TelegamiBotBuilder AddScene<TScene>() where TScene : class, IScene
    {
        ServiceCollection.AddScoped<TScene>();
        return this;
    }

    /// <summary>
    /// Registers all IScene from assemblies
    /// </summary>
    /// <param name="assemblyMarkers"></param>
    /// <returns></returns>
    public TelegamiBotBuilder AddScenes(params Type[] assemblyMarkers)
    {
        var assemblies = assemblyMarkers.Select(x => x.Assembly).Distinct().ToArray();
        return AddScenes(assemblies);
    }

    /// <summary>
    /// Registers all IScene from assemblies
    /// </summary>
    /// <param name="assemblies"></param>
    /// <returns></returns>
    public TelegamiBotBuilder AddScenes(params Assembly[] assemblies)
    {
        var registeredTypes = ServiceCollection
            .Where(x => typeof(IScene).IsAssignableFrom(x.ServiceType))
            .Select(x => x.ServiceType)
            .ToHashSet();

        var foundTypes = assemblies
            .SelectMany(x => x.GetTypes())
            .Where(x => x.IsClass && !x.IsAbstract && typeof(IScene).IsAssignableFrom(x));

        foreach (var type in foundTypes)
        {
            if (registeredTypes.Add(type))
            {
                ServiceCollection.AddScoped(type);
            }
        }

        return this;
    }


    /// <summary>
    /// Registers ITelegamiCommandHandler
    /// </summary>
    /// <returns></returns>
    public TelegamiBotBuilder AddCommand<TTelegamiCommandHandler>() where TTelegamiCommandHandler : class, ITelegamiCommandHandler
    {
        ServiceCollection.AddScoped<TTelegamiCommandHandler>();
        return this;
    }

    /// <summary>
    /// Registers all ITelegamiCommandHandler from assemblies
    /// </summary>
    /// <param name="assemblyMarkers"></param>
    /// <returns></returns>
    public TelegamiBotBuilder AddCommands(params Type[] assemblyMarkers)
    {
        var assemblies = assemblyMarkers.Select(x => x.Assembly).Distinct().ToArray();
        return AddCommands(assemblies);
    }

    /// <summary>
    /// Registers all ITelegamiCommandHandler from assemblies
    /// </summary>
    /// <param name="assemblies"></param>
    /// <returns></returns>
    public TelegamiBotBuilder AddCommands(params Assembly[] assemblies)
    {
        var commands = ServiceCollection
            .Where(x => typeof(ITelegamiCommandHandler).IsAssignableFrom(x.ServiceType))
            .Select(x => x.ServiceType)
            .ToHashSet();

        var commandTypes = assemblies
            .SelectMany(x => x.GetTypes())
            .Where(x => x.IsClass && !x.IsAbstract && typeof(ITelegamiCommandHandler).IsAssignableFrom(x));

        foreach (var commandType in commandTypes)
        {
            if (commands.Add(commandType))
            {
                ServiceCollection.AddScoped(commandType);
            }
        }

        return this;
    }

    /// <summary>
    /// Registers ITelegamiMiddleware
    /// </summary>
    /// <returns></returns>
    public TelegamiBotBuilder AddMiddleware<TMiddleware>() where TMiddleware : class, ITelegamiMiddleware
    {
        ServiceCollection.AddScoped<TMiddleware>();
        return this;
    }

    /// <summary>
    /// Registers all ITelegamiMiddleware from assemblies
    /// </summary>
    /// <param name="assemblyMarkers"></param>
    /// <returns></returns>
    public TelegamiBotBuilder AddMiddlewares(params Type[] assemblyMarkers)
    {
        var assemblies = assemblyMarkers.Select(x => x.Assembly).Distinct().ToArray();
        return AddMiddlewares(assemblies);
    }

    /// <summary>
    /// Registers all ITelegamiMiddleware from assemblies
    /// </summary>
    /// <param name="assemblies"></param>
    /// <returns></returns>
    public TelegamiBotBuilder AddMiddlewares(params Assembly[] assemblies)
    {
        var middlewares = ServiceCollection
            .Where(x => typeof(ITelegamiMiddleware).IsAssignableFrom(x.ServiceType))
            .Select(x => x.ServiceType)
            .ToHashSet();

        var middlewareTypes = assemblies
            .SelectMany(x => x.GetTypes())
            .Where(x => x.IsClass && !x.IsAbstract && typeof(ITelegamiMiddleware).IsAssignableFrom(x));

        foreach (var middlewareType in middlewareTypes)
        {
            if (middlewares.Add(middlewareType))
            {
                ServiceCollection.AddScoped(middlewareType);
            }
        }

        return this;
    }
}

/// <summary>Provides extension methods for registering Telegami bots with dependency injection.</summary>
public static class ServiceCollectionEx
{
    /// <summary>Registers the default Telegami bot using its Telegram token.</summary>
    /// <param name="serviceCollection">The service collection to register the bot with.</param>
    /// <param name="token">The bot token issued by Telegram.</param>
    /// <returns>A builder for registering the bot’s services.</returns>
    public static TelegamiBotBuilder AddTelegamiBot(this IServiceCollection serviceCollection, string token)
    {
        return serviceCollection.AddTelegamiBot(TelegamiBot.DefaultKey, config =>
        {
            config.Token = token;
        });
    }

    /// <summary>Registers a named Telegami bot using its Telegram token.</summary>
    /// <param name="serviceCollection">The service collection to register the bot with.</param>
    /// <param name="key">The application key used to look up this bot.</param>
    /// <param name="token">The bot token issued by Telegram.</param>
    /// <returns>A builder for registering the bot’s services.</returns>
    public static TelegamiBotBuilder AddTelegamiBot(this IServiceCollection serviceCollection, string key, string token)
    {
        return serviceCollection.AddTelegamiBot(key, config =>
        {
            config.Token = token;
        });
    }

    /// <summary>Registers the default Telegami bot with service-provider configuration.</summary>
    /// <param name="serviceCollection">The service collection to register the bot with.</param>
    /// <param name="configure">Configures the bot with access to the application’s service provider when the bot is created.</param>
    /// <returns>A builder for registering the bot’s services.</returns>
    public static TelegamiBotBuilder AddTelegamiBot(this IServiceCollection serviceCollection, Action<IServiceProvider, TelegamiBotConfig> configure)
    {
        return AddTelegamiBot(serviceCollection, TelegamiBot.DefaultKey, configure);
    }

    /// <summary>Registers the default Telegami bot with the supplied configuration callback.</summary>
    /// <param name="serviceCollection">The service collection to register the bot with.</param>
    /// <param name="configure">Configures the bot when its singleton instance is created.</param>
    /// <returns>A builder for registering the bot’s services.</returns>
    public static TelegamiBotBuilder AddTelegamiBot(this IServiceCollection serviceCollection, Action<TelegamiBotConfig> configure)
    {
        return AddTelegamiBot(serviceCollection, TelegamiBot.DefaultKey, configure);
    }

    /// <summary>Registers a named Telegami bot with service-provider configuration.</summary>
    /// <param name="serviceCollection">The service collection to register the bot with.</param>
    /// <param name="key">The application key used to look up this bot.</param>
    /// <param name="configure">Configures the bot with access to the application’s service provider when the bot is created.</param>
    /// <returns>A builder for registering the bot’s services.</returns>
    public static TelegamiBotBuilder AddTelegamiBot(this IServiceCollection serviceCollection, string key,
        Action<IServiceProvider, TelegamiBotConfig> configure)
    {
        if (serviceCollection.All(x => x.ServiceType != typeof(TelegamiBotsManager)))
        {
            serviceCollection.AddSingleton<TelegamiBotsManager>();
        }

        serviceCollection.AddSingleton(x =>
        {
            var config = new TelegamiBotConfig();
            configure(x, config);

            return new TelegamiBot(x, key, config);
        });

        return new TelegamiBotBuilder(key, serviceCollection);
    }

    /// <summary>Registers a named Telegami bot with the supplied configuration callback.</summary>
    /// <param name="serviceCollection">The service collection to register the bot with.</param>
    /// <param name="key">The application key used to look up this bot.</param>
    /// <param name="configure">Configures the bot when its singleton instance is created.</param>
    /// <returns>A builder for registering the bot’s services.</returns>
    public static TelegamiBotBuilder AddTelegamiBot(this IServiceCollection serviceCollection, string key, Action<TelegamiBotConfig> configure)
    {
        if (serviceCollection.All(x => x.ServiceType != typeof(TelegamiBotsManager)))
        {
            serviceCollection.AddSingleton<TelegamiBotsManager>();
        }

        serviceCollection.AddSingleton(x =>
        {
            var config = new TelegamiBotConfig();
            configure(config);

            return new TelegamiBot(x, key, config);
        });

        return new TelegamiBotBuilder(key, serviceCollection);
    }
}