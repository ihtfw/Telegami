using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Telegami.Outbox;

/// <summary>Telegram send operation represented by a queue entry.</summary>
public enum OutboxMessageKind
{
    /// <summary>A text message.</summary>
    Text,
    /// <summary>A photo with an optional caption.</summary>
    Photo,
    /// <summary>A video with an optional caption.</summary>
    Video,
    /// <summary>An audio track with an optional caption.</summary>
    Audio,
    /// <summary>A general file with an optional caption.</summary>
    Document
}

/// <summary>A text message or single attachment for a numeric Telegram chat ID.</summary>
public sealed record OutboxMessage(long ChatId, string? Text = null)
{
    /// <summary>Which Telegram operation to use. Defaults to text.</summary>
    public OutboxMessageKind Kind { get; init; }
    /// <summary>A Telegram file ID, URL, or caller-owned stream. Supply FilePath instead for a local file.</summary>
    public InputFile? Attachment { get; init; }
    /// <summary>Local file to copy into queue storage before acknowledging the job.</summary>
    public string? FilePath { get; init; }
    /// <summary>Formatting mode for the text or caption.</summary>
    public ParseMode ParseMode { get; init; }
    /// <summary>Set to true to disable link previews in this text message.</summary>
    public bool DisableWebPagePreview { get; init; }
    /// <summary>Inline keyboard captured when the message is enqueued.</summary>
    public InlineKeyboardMarkup? Buttons { get; init; }
    /// <summary>Negative chat IDs use group pacing by default. Set false for a known channel.</summary>
    public bool? IsGroup { get; init; }
    /// <summary>Forum topic in a supergroup or topic-enabled private chat.</summary>
    public int? MessageThreadId { get; init; }
    /// <summary>Topic in a channel's direct messages chat.</summary>
    public long? DirectMessagesTopicId { get; init; }

    /// <summary>Create a text message for a chat or topic.</summary>
    public static OutboxMessage FromText(long chatId, string text, int? messageThreadId = null,
        long? directMessagesTopicId = null) =>
        new(chatId, text) { MessageThreadId = messageThreadId, DirectMessagesTopicId = directMessagesTopicId };

    /// <summary>Create a photo from a Telegram file ID, URL or stream with an optional caption.</summary>
    public static OutboxMessage Photo(long chatId, InputFile attachment, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Photo, caption, messageThreadId, directMessagesTopicId, attachment: attachment);

    /// <summary>Create a photo from a local file with an optional caption.</summary>
    public static OutboxMessage PhotoFromFile(long chatId, string filePath, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Photo, caption, messageThreadId, directMessagesTopicId, filePath: filePath);

    /// <summary>Create a video from a Telegram file ID, URL or stream with an optional caption.</summary>
    public static OutboxMessage Video(long chatId, InputFile attachment, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Video, caption, messageThreadId, directMessagesTopicId, attachment: attachment);

    /// <summary>Create a video from a local file with an optional caption.</summary>
    public static OutboxMessage VideoFromFile(long chatId, string filePath, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Video, caption, messageThreadId, directMessagesTopicId, filePath: filePath);

    /// <summary>Create an audio from a Telegram file ID, URL or stream with an optional caption.</summary>
    public static OutboxMessage Audio(long chatId, InputFile attachment, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Audio, caption, messageThreadId, directMessagesTopicId, attachment: attachment);

    /// <summary>Create an audio from a local file with an optional caption.</summary>
    public static OutboxMessage AudioFromFile(long chatId, string filePath, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Audio, caption, messageThreadId, directMessagesTopicId, filePath: filePath);

    /// <summary>Create a document from a Telegram file ID, URL or stream with an optional caption.</summary>
    public static OutboxMessage Document(long chatId, InputFile attachment, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Document, caption, messageThreadId, directMessagesTopicId, attachment: attachment);

    /// <summary>Create a document from a local file with an optional caption.</summary>
    public static OutboxMessage DocumentFromFile(long chatId, string filePath, string? caption = null,
        int? messageThreadId = null, long? directMessagesTopicId = null) =>
        Media(chatId, OutboxMessageKind.Document, caption, messageThreadId, directMessagesTopicId, filePath: filePath);

    private static OutboxMessage Media(long chatId, OutboxMessageKind kind, string? caption, int? messageThreadId,
        long? directMessagesTopicId, InputFile? attachment = null, string? filePath = null) =>
        new(chatId, caption)
        {
            Kind = kind, Attachment = attachment, FilePath = filePath,
            MessageThreadId = messageThreadId, DirectMessagesTopicId = directMessagesTopicId
        };
}

/// <summary>Immutable provider-neutral snapshot. Uploaded bytes are stored separately under the job ID.</summary>
public sealed record OutboxContent(long ChatId, bool IsGroup, OutboxMessageKind Kind, string? Text,
    ParseMode ParseMode, string? KeyboardJson, string? FileId, string? Url, string? FileName)
{
    /// <inheritdoc cref="OutboxMessage.DisableWebPagePreview"/>
    public bool DisableWebPagePreview { get; init; }
    /// <inheritdoc cref="OutboxMessage.MessageThreadId"/>
    public int? MessageThreadId { get; init; }
    /// <inheritdoc cref="OutboxMessage.DirectMessagesTopicId"/>
    public long? DirectMessagesTopicId { get; init; }

    /// <summary>Create the initial receipt with the same destination as this payload.</summary>
    public OutboxStatus CreatePendingStatus(Guid id) =>
        new(id, ChatId) { MessageThreadId = MessageThreadId, DirectMessagesTopicId = DirectMessagesTopicId };

    internal static OutboxContent Snapshot(OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.MessageThreadId.HasValue && message.DirectMessagesTopicId.HasValue)
            throw new ArgumentException("Supply only one of MessageThreadId and DirectMessagesTopicId.", nameof(message));
        if (!Enum.IsDefined(message.Kind) || message.ChatId == 0)
            throw new ArgumentException("Supply a valid message kind and numeric chat ID.", nameof(message));
        if (message.Kind == OutboxMessageKind.Text)
        {
            ArgumentException.ThrowIfNullOrEmpty(message.Text);
            if (message.Attachment != null || message.FilePath != null)
                throw new ArgumentException("Use a media message kind for an attachment.");
        }
        else if ((message.Attachment == null) == (message.FilePath == null))
            throw new ArgumentException("Supply exactly one attachment source.");

        var keyboard = message.Buttons == null ? null : JsonSerializer.Serialize(message.Buttons, JsonBotAPI.Options);
        var fileName = message.FilePath == null ? null : Path.GetFileName(message.FilePath);
        string? fileId = null, url = null;
        switch (message.Attachment)
        {
            case InputFileStream stream:
                if (stream.Content?.CanRead != true) throw new ArgumentException("Supply a readable attachment stream.");
                fileName = string.IsNullOrEmpty(stream.FileName) ? "attachment" : stream.FileName;
                break;
            case InputFileId reference:
                ArgumentException.ThrowIfNullOrEmpty(reference.Id);
                fileId = reference.Id;
                break;
            case InputFileUrl reference:
                url = reference.Url.ToString();
                break;
            case null:
                break;
            default:
                throw new ArgumentException("Unsupported attachment source.");
        }
        return new(message.ChatId, message.IsGroup ?? message.ChatId < 0, message.Kind, message.Text,
            message.ParseMode, keyboard, fileId, url, fileName)
        {
            DisableWebPagePreview = message.DisableWebPagePreview,
            MessageThreadId = message.MessageThreadId,
            DirectMessagesTopicId = message.DirectMessagesTopicId
        };
    }

    internal async Task<Message> SendAsync(ITelegramBotClient client, Stream? upload, CancellationToken ct)
    {
        var buttons = KeyboardJson == null ? null :
            JsonSerializer.Deserialize<InlineKeyboardMarkup>(KeyboardJson, JsonBotAPI.Options);
        if (Kind == OutboxMessageKind.Text)
            return await client.SendMessage(ChatId, Text!, ParseMode, replyMarkup: buttons,
                linkPreviewOptions: DisableWebPagePreview ? LinkPreviewOptions.Disabled : null,
                messageThreadId: MessageThreadId, directMessagesTopicId: DirectMessagesTopicId, cancellationToken: ct).ConfigureAwait(false);

        InputFile file = upload != null ? InputFile.FromStream(upload, FileName) :
            FileId != null ? InputFile.FromFileId(FileId) : InputFile.FromUri(Url!);
        var response = Kind switch
        {
            OutboxMessageKind.Photo => client.SendPhoto(ChatId, file, Text, ParseMode, replyMarkup: buttons,
                messageThreadId: MessageThreadId, directMessagesTopicId: DirectMessagesTopicId, cancellationToken: ct),
            OutboxMessageKind.Audio => client.SendAudio(ChatId, file, Text, ParseMode, replyMarkup: buttons,
                messageThreadId: MessageThreadId, directMessagesTopicId: DirectMessagesTopicId, cancellationToken: ct),
            OutboxMessageKind.Video => client.SendVideo(ChatId, file, Text, ParseMode, replyMarkup: buttons,
                messageThreadId: MessageThreadId, directMessagesTopicId: DirectMessagesTopicId, cancellationToken: ct),
            OutboxMessageKind.Document => client.SendDocument(ChatId, file, Text, ParseMode, replyMarkup: buttons,
                messageThreadId: MessageThreadId, directMessagesTopicId: DirectMessagesTopicId, cancellationToken: ct),
            _ => throw new InvalidOperationException($"Unsupported message kind: {Kind}.")
        };
        return await response.ConfigureAwait(false);
    }
}
