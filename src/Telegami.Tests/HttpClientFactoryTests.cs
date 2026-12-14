using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Telegami.Extensions;
using Telegram.Bot;

namespace Telegami.Tests;

public class HttpClientFactoryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BotCanBeCreatedWithoutCustomHttpClient(bool setNullReturningFactory)
    {
        var config = new TelegamiBotConfig { Token = "123:local-test" };
        if (setNullReturningFactory)
            config.HttpClientFactory = () => null;

        using var provider = new ServiceCollection().BuildServiceProvider();
        var bot = new TelegamiBot(provider, TelegamiBot.DefaultKey, config);

        Assert.Equal(123L, bot.Client.BotId);
    }

    [Fact]
    public async Task FirstResolutionInvokesFactoryOnceAndRequestsUseItsClient()
    {
        var handler = new GetMeHandler();
        using var httpClient = new HttpClient(handler);
        var factoryCalls = 0;
        var services = new ServiceCollection();
        services.AddTelegamiBot(config =>
        {
            config.Token = "123:local-test";
            config.HttpClientFactory = () =>
            {
                factoryCalls++;
                return httpClient;
            };
        });

        using var provider = services.BuildServiceProvider();
        Assert.Equal(0, factoryCalls);
        var bot = provider.GetRequiredService<TelegamiBot>();
        Assert.Equal(1, factoryCalls);
        Assert.Same(bot, provider.GetRequiredService<TelegamiBot>());

        await bot.Client.GetMe(TestContext.Current.CancellationToken);
        await bot.Client.GetMe(TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.RequestCount);
        Assert.Equal(1, factoryCalls);
    }

    private sealed class GetMeHandler : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"ok":true,"result":{"id":123,"is_bot":true,"first_name":"Bot"}}""",
                    Encoding.UTF8, "application/json")
            });
        }
    }
}
