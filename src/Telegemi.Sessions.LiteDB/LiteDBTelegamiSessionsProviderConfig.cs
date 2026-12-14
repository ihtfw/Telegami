using LiteDB;

namespace Telegami.Sessions.LiteDB;

/// <summary>Configures the LiteDB database used to store sessions.</summary>
public class LiteDBTelegamiSessionsProviderConfig
{
    /// <summary>Gets or sets the database connection string. The default filename is TelegamiSessions.db.</summary>
    public ConnectionString ConnectionString { get; set; } = new()
    {
        Filename = "TelegamiSessions.db"
    };
}