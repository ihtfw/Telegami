using System.Security.Cryptography;
using System.Text;
using Telegami.Extensions;

namespace Telegami.Outbox.LiteDB;

/// <summary>Registers durable outbox storage with the bot builder.</summary>
public static class LiteDBOutboxExtensions
{
    /// <summary>Store the outbox in a dedicated database per bot key inside the supplied directory.</summary>
    public static TelegamiBotBuilder AddLiteDBOutbox(this TelegamiBotBuilder builder, string directory = ".",
        Action<OutboxOptions>? configure = null)
    {
        var root = Path.GetFullPath(directory);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.Key)));
        return builder.AddOutbox(_ =>
        {
            Directory.CreateDirectory(root);
            return new LiteDBOutboxStore(Path.Combine(root, $"TelegamiOutbox-{key}.db"));
        }, configure);
    }
}
