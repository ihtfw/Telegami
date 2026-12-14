using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Telegami.Extensions;
using Telegami.Outbox;

namespace Telegami.Tests;

public class OutboxLifecycleTests
{
    [Fact]
    public async Task LaunchUsesQueuedClientWithoutSdkRetriesAndDisposeSettlesTheActiveSend()
    {
        var ct = TestContext.Current.CancellationToken;
        using var handler = new BotApi();
        using var http = new HttpClient(handler);
        var services = new ServiceCollection();
        var failures = new TaskCompletionSource<OutboxStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        services.AddTelegamiBot(config =>
        {
            config.Token = "123:local-test";
            config.HttpClientFactory = () => http;
        }).AddInMemoryOutbox(options =>
        {
            options.RetryPolicy = error => error.Exception is Telegram.Bot.Exceptions.ApiRequestException
                ? OutboxDecision.Failed : OutboxDecision.Unknown;
            options.OnFailedAsync = status => { failures.TrySetResult(status); return Task.CompletedTask; };
        });
        await using var provider = services.BuildServiceProvider();
        var bot = provider.GetRequiredService<TelegamiBot>();
        var first = await bot.Outbox.EnqueueAsync(new(1, "first"), ct);
        var second = await bot.Outbox.EnqueueAsync(new(1, "second"), ct);
        Assert.Equal(0, handler.Sends);
        await Task.WhenAll(bot.LaunchAsync(), bot.LaunchAsync());
        var failure = await failures.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        Assert.Equal(first, failure.Id);
        Assert.Equal(429, failure.TelegramErrorCode);
        Assert.Equal(1, failure.Attempts);
        await handler.SecondSend.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        await bot.DisposeAsync();
        Assert.Equal(2, handler.Sends);
        Assert.Equal(OutboxState.Unknown, (await bot.Outbox.GetStatusAsync(second, ct))?.State);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => bot.Outbox.EnqueueAsync(new(1, "third"), ct));
    }

    private sealed class BotApi : HttpMessageHandler
    {
        public readonly TaskCompletionSource SecondSend = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _sends;
        public int Sends => Volatile.Read(ref _sends);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var method = request.RequestUri!.Segments.Last();
            if (method.Equals("getMe", StringComparison.OrdinalIgnoreCase))
                return Json(HttpStatusCode.OK, """{"ok":true,"result":{"id":123,"is_bot":true,"first_name":"Test"}}""");
            if (method.Equals("sendMessage", StringComparison.OrdinalIgnoreCase))
            {
                if (Interlocked.Increment(ref _sends) == 1)
                    return Json(HttpStatusCode.TooManyRequests,
                        """{"ok":false,"error_code":429,"description":"Flood","parameters":{"retry_after":1}}""");
                SecondSend.TrySetResult();
            }
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException("The simulated long poll or send should end by cancellation.");
        }

        private static HttpResponseMessage Json(HttpStatusCode code, string content) =>
            new(code) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
    }
}
