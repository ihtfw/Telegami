using Microsoft.Extensions.DependencyInjection;
using Telegami.Extensions;

namespace Telegami.Outbox;

/// <summary>Registers a bot-specific outgoing queue and its storage.</summary>
public static class OutboxBuilderExtensions
{
    /// <summary>Enable an in-memory queue for this bot.</summary>
    public static TelegamiBotBuilder AddInMemoryOutbox(this TelegamiBotBuilder builder, Action<OutboxOptions>? configure = null)
        => builder.AddOutbox(_ => new InMemoryOutboxStore(), configure);

    /// <summary>Register a custom, bot-scoped storage provider using the standard dispatcher.</summary>
    public static TelegamiBotBuilder AddOutbox(this TelegamiBotBuilder builder, Func<IServiceProvider, IMessageOutboxStore> store,
        Action<OutboxOptions>? configure = null)
    {
        var options = new OutboxOptions();
        configure?.Invoke(options);
        options.Validate();
        builder.ServiceCollection.AddKeyedSingleton(builder.Key, options);
        builder.ServiceCollection.AddKeyedSingleton<IMessageOutboxStore>(builder.Key, (services, _) => store(services));
        return builder;
    }
}
