using Microsoft.Extensions.DependencyInjection;
using Telegami.Controls.DatePicker;
using Telegami.Scenes;
using Telegami.Sessions;

namespace Telegami.Tests;

public class SceneTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ParentReceivesSelectedDateOnReentry(bool clickDay)
    {
#pragma warning disable CS0618 // The date picker is a public, experimental control.
        DateOnly? result = null;
        var parent = new Scene();
        parent.Enter((MessageContext ctx) => ctx.EnterSceneAsync("picker"));
        parent.ReEnter((MessageContext ctx) =>
        {
            var state = ctx.Session.Get<DatePickerWizardSceneState>();
            if (state.Day is int day)
                result = new DateOnly(state.Year!.Value, state.Month!.Value, day);
        });
        using var app = new TestBot(bot =>
        {
            bot.AddScene("order", parent).AddScene("picker", new DatePickerWizardScene());
            bot.Command("order", (MessageContext ctx) => ctx.EnterSceneAsync("order"));
        });
        await app.ProcessAsync(TestBot.Text("/order"));
        await app.ProcessAsync(TestBot.Text("2024"));
        await app.ProcessAsync(TestBot.Click("february"));
        await app.ProcessAsync(clickDay ? TestBot.Click("day_29") : TestBot.Text("29"));
        Assert.Equal(new DateOnly(2024, 2, 29), result);
        var session = await app.Bot.SessionsProvider.GetAsync(new TelegamiSessionKey(TestBot.Chat.Id, null, 1));
        Assert.Equal("order", Assert.Single(session!.Scenes).Name);
#pragma warning restore CS0618
    }

    [SubScene(typeof(Self))]
    private sealed class Self : Scene { }

    [SubScene(typeof(Child))]
    private sealed class Parent : Scene { }

    [SubScene(typeof(Parent))]
    private sealed class Child : Scene { }

    [Theory]
    [InlineData(typeof(Self))]
    [InlineData(typeof(Parent))]
    public async Task RegistrationTerminatesForCycles(Type root)
    {
        var manager = new ScenesManager();
        var token = TestContext.Current.CancellationToken;
        await Task.Run(() => manager.Add(root.Name, root), token).WaitAsync(TimeSpan.FromSeconds(5), token);
        using var services = new ServiceCollection().AddSingleton(new Self()).AddSingleton(new Parent())
            .AddSingleton(new Child()).BuildServiceProvider();
        Assert.True(manager.TryGet(root.Name, services, out _));
        if (root == typeof(Parent))
            Assert.True(manager.TryGet(nameof(Child), services, out _));
        Assert.Throws<ArgumentException>(() => manager.Add(root.Name, root));
    }

    [SubScene(typeof(Left))]
    [SubScene(typeof(Right))]
    private sealed class Root : Scene { }
    [SubScene(typeof(Leaf))]
    private sealed class Left : Scene { }
    [SubScene(typeof(Leaf))]
    [SubScene("alias", typeof(Leaf))]
    private sealed class Right : Scene { }
    private sealed class Leaf : Scene { }

    [Fact]
    public void SharedSubsceneResolvesUnderEachRegisteredName()
    {
        var manager = new ScenesManager();
        var root = new Root();
        manager.Add("root", root);
        using var services = new ServiceCollection().AddSingleton(new Leaf()).BuildServiceProvider();
        Assert.True(manager.TryGet(nameof(Leaf), services, out var leaf));
        Assert.True(manager.TryGet("alias", services, out var alias));
        Assert.Same(leaf, alias);
        Assert.Throws<ArgumentException>(() => manager.Add("root", root));
    }
}
