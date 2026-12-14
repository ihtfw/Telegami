using Telegami.MessageHandlers;
using Telegami.Sessions;
using Telegram.Bot.Types.Enums;

namespace Telegami.Tests;

public class UpdateTests
{
    [Fact]
    public async Task GroupButtonUsesClickerForBothContextAndSession()
    {
        using var app = new TestBot(bot => bot.CallbackQuery("choose", (MessageContext ctx) =>
        {
            ctx.Session.Set("owner", ctx.From.Id.ToString());
        }));

        foreach (var id in new long[] { 10, 20 })
            await app.ProcessAsync(TestBot.Click("choose", id));

        foreach (var id in new long[] { 10, 20 })
        {
            var session = await app.Bot.SessionsProvider.GetAsync(new TelegamiSessionKey(TestBot.Chat.Id, null, id));
            Assert.Equal(id.ToString(), session?.GetOrDefault("owner"));
        }
    }

    [Fact]
    public async Task TimeoutAppliesToMessagesButIgnoresAgeOfButtonMenu()
    {
        var events = new List<string>();
        using var app = new TestBot(bot =>
        {
            bot.CallbackQuery("choose", () => events.Add("click"));
            bot.On(MessageType.Text, (MessageContext ctx) => events.Add(ctx.Message.Text!));
        });
        var old = DateTime.UtcNow.AddHours(-2);
        await app.ProcessAsync(TestBot.Text("old", old));
        await app.ProcessAsync(TestBot.Click("choose", messageDate: old));
        await app.ProcessAsync(TestBot.Text("fresh"));
        Assert.Equal(["click", "fresh"], events);
    }

    [Fact]
    public async Task ReplacementSessionReachesNextUpdate()
    {
        string? saved = null;
        using var app = new TestBot(bot =>
        {
            bot.Use(async (ctx, next) =>
            {
                if (ctx.Message.Text == "replace")
                    ctx.Session = new TelegamiSession { KeyValues = { ["marker"] = "replacement" } };
                await next(ctx);
            });
            bot.Hears("read", (MessageContext ctx) => { saved = ctx.Session.GetOrDefault("marker"); });
        });
        await app.ProcessAsync(TestBot.Text("replace"));
        await app.ProcessAsync(TestBot.Text("read"));
        Assert.Equal("replacement", saved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddressedCommandRespectsPriorityAndManualHandling(bool handled)
    {
        var events = new List<string>();
        using var app = new TestBot(bot =>
        {
            bot.Command("order", () => events.Add("second"));
            bot.Command("order", (MessageContext ctx) =>
            {
                events.Add(ctx.BotCommand!.Arguments);
                ctx.IsHandled = handled;
            }, new MessageHandlerOptions(UserHandling: true, Priority: 10));
        });
        await app.ProcessAsync(TestBot.Text("/order@OtherBot wrong"));
        await app.ProcessAsync(TestBot.Text("/order@TestBot pizza"));
        Assert.Equal(handled ? ["pizza"] : new[] { "pizza", "second" }, events);
    }
}
