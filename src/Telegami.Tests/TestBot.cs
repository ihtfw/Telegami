using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Telegami.Tests;

internal sealed class RecordingClient() : TelegramBotClient("123:local-test")
{
    public List<SendMessageRequest> Messages { get; } = [];

    public override Task<TResponse> SendRequest<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request is SendMessageRequest send)
            Messages.Add(send);
        else if (request is not EditMessageReplyMarkupRequest)
            throw new InvalidOperationException($"Unexpected Telegram request: {request.GetType().Name}");

        var response = new Message { Id = Messages.Count, Chat = TestBot.Chat };
        return Task.FromResult((TResponse)(object)response);
    }
}

internal sealed class TestBot : IDisposable
{
    internal static readonly Chat Chat = new() { Id = -42, Type = ChatType.Group };
    private static readonly User BotUser = new() { Id = 123, FirstName = "Bot", Username = "TestBot", IsBot = true };
    private readonly ServiceProvider _services = new ServiceCollection().BuildServiceProvider();
    private ExceptionDispatchInfo? _error;
    public TelegamiBot Bot { get; }

    public TestBot(Action<TelegamiBot> configure)
    {
        Bot = new TelegamiBot(_services, "test", new TelegamiBotConfig(), new RecordingClient());
        Bot.OnUnhandledException((_, _, error) =>
        {
            _error = ExceptionDispatchInfo.Capture(error);
            return Task.CompletedTask;
        });
        configure(Bot);
        Bot.BuildPipeline(BotUser);
    }

    public async Task ProcessAsync(Update update)
    {
        await Bot.ProcessUpdateAsync(update, TestContext.Current.CancellationToken);
        _error?.Throw();
    }

    public static Update Text(string text, DateTime? date = null) => new()
    {
        Message = new Message { Id = 1, Chat = Chat, From = User(1), Text = text, Date = date ?? DateTime.UtcNow }
    };

    public static Update Click(string data, long userId = 1, DateTime? messageDate = null) => new()
    {
        CallbackQuery = new CallbackQuery
        {
            Id = "click", ChatInstance = "group", From = User(userId), Data = data,
            Message = new Message { Id = 2, Chat = Chat, From = BotUser, Date = messageDate ?? DateTime.UtcNow }
        }
    };

    private static User User(long id) => new() { Id = id, FirstName = $"User {id}" };

    public void Dispose() => _services.Dispose();
}
