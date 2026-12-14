using Telegami.Extensions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Telegami.Tests;

public class LongMessageTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(4096, 1)]
    [InlineData(4097, 2)]
    public async Task PreservesTextAndSendOptions(int length, int expectedCount)
    {
        var client = new RecordingClient();
        var text = new string('a', length);
        var sent = await client.SendLongMessage(42, text, messageThreadId: 7, disableNotification: true,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expectedCount, sent.Length);
        Assert.Equal(text, string.Concat(client.Messages.Select(message => message.Text)));
        Assert.All(client.Messages, message =>
        {
            Assert.InRange(message.Text.Length, 1, 4096);
            Assert.Equal(7, message.MessageThreadId);
            Assert.True(message.DisableNotification);
        });
    }

    [Fact]
    public async Task MovesWholeEmojiToNextChunk()
    {
        var client = new RecordingClient();
        var prefix = new string('a', 4095);
        var emoji = new MessageEntity { Type = MessageEntityType.CustomEmoji, Offset = 4095, Length = 2, CustomEmojiId = "27" };
        await client.SendLongMessage(42, prefix + "🍕" + new string('b', 4095), entities: [emoji],
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([prefix, "🍕" + new string('b', 4094), "b"], client.Messages.Select(m => m.Text));
        var moved = Assert.Single(client.Messages[1].Entities!);
        Assert.Equal((0, 2, "27"), (moved.Offset, moved.Length, moved.CustomEmojiId));
    }

    [Fact]
    public async Task ClipsSpanningEntitiesAndRebasesFollowingLink()
    {
        var client = new RecordingClient();
        var bold = new MessageEntity { Type = MessageEntityType.Bold, Offset = 4093, Length = 6 };
        var link = new MessageEntity
        {
            Type = MessageEntityType.TextLink, Url = "https://example.org", Offset = 4099, Length = 4
        };
        await client.SendLongMessage(42, new string('x', 4103), entities: [bold, link],
            cancellationToken: TestContext.Current.CancellationToken);
        var first = Assert.Single(client.Messages[0].Entities!);
        Assert.Equal((MessageEntityType.Bold, 4093, 3), (first.Type, first.Offset, first.Length));
        Assert.Collection(client.Messages[1].Entities!,
            part => Assert.Equal((MessageEntityType.Bold, 0, 3), (part.Type, part.Offset, part.Length)),
            part => Assert.Equal((MessageEntityType.TextLink, 3, 4, link.Url), (part.Type, part.Offset, part.Length, part.Url)));
        Assert.Equal((4093, 6), (bold.Offset, bold.Length));
        Assert.Equal(4099, link.Offset);
    }
}
