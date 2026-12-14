# Queued broadcasts

Enable an outbox on each bot that sends broadcasts. The in-memory provider ships with Telegami. For a queue that survives restarts, install `Telegami.Outbox.LiteDB` and use the same directory and bot registration key on every launch. The package creates a database per key. Run one process per bot.

```csharp
using Microsoft.Extensions.DependencyInjection;
using Telegami;
using Telegami.Extensions;
using Telegami.Outbox;
using Telegami.Outbox.LiteDB;

var services = new ServiceCollection();
var registration = services.AddTelegamiBot(token);
registration.AddLiteDBOutbox("data/outbox", Configure);
// For an in-memory queue, replace the line above with registration.AddInMemoryOutbox(Configure).

await using var provider = services.BuildServiceProvider();
var bots = provider.GetRequiredService<TelegamiBotsManager>();
var bot = bots.Get();
await bots.LaunchAsync();

foreach (long chatId in subscribers)
{
    var report = OutboxMessage.FromText(chatId, "Your report is ready: https://example.org/report")
        with { DisableWebPagePreview = true };
    Guid jobId = await bot.Outbox.EnqueueAsync(report, ct);
    // Keep jobId to look up or await delivery later.
}

// Keep the service provider alive for the lifetime of the bot.
static void Configure(OutboxOptions options)
{
    options.OnFailedAsync = status =>
    {
        Console.Error.WriteLine($"Outbox {status.Id}, chat {status.ChatId}, {status.State}: {status.Error}");
        return Task.CompletedTask;
    };
}
```

`EnqueueAsync` acknowledges storage. The dispatcher starts at `LaunchAsync`. A `Sent` receipt includes the message ID returned by Telegram. Disposing the bot or its DI provider stops dispatch and settles active attempts. An in-memory queue and its receipts live for the lifetime of the process. LiteDB retains terminal receipts and releases completed payloads and attachments.

## Files, formatting and topics

Set `DisableWebPagePreview` on a text message to suppress its link preview. By default, Telegram decides whether to show a preview.

```csharp
var document = OutboxMessage.DocumentFromFile(chatId, reportPath, caption: "December report");
var id = await bot.Outbox.EnqueueAsync(document, ct);

var photo = OutboxMessage.Photo(chatId, "photo-id", caption: "<b>Ready</b>", messageThreadId: topicId) with
{
    ParseMode = Telegram.Bot.Types.Enums.ParseMode.Html,
    Buttons = keyboard
};
var result = await bot.Outbox.EnqueueAndWaitAsync(photo, ct);
```

`Photo`, `Video`, `Audio` and `Document` accept a Telegram file ID, a URL string, or an `InputFile` such as `InputFile.FromStream(stream, "report.pdf")`. For local paths, use `PhotoFromFile`, `VideoFromFile`, `AudioFromFile` or `DocumentFromFile`. After enqueue completes, you can delete the source file or dispose the stream. Telegram fetches URLs at send time. Reusing a Telegram file ID avoids copying the same file into storage for every recipient. You can also use the `OutboxMessage` constructor and set its properties yourself.

Use `messageThreadId` for a forum topic in a supergroup or topic-enabled private chat. Use `directMessagesTopicId` for a channel's direct messages topic. Supply at most one. Topics in a chat share its queue order and rate limit. [Telegram Bot API](https://core.telegram.org/bots/api#sendmessage)

## Waiting for delivery

```csharp
Guid jobId = await bot.Outbox.EnqueueAsync(OutboxMessage.FromText(chatId, "Report ready"), ct);
// This can also run after a restart when using the same LiteDB outbox.
OutboxStatus receipt = await bot.Outbox.WaitForCompletionAsync(jobId, ct);
if (receipt.State == OutboxState.Sent)
    Console.WriteLine($"Telegram message ID {receipt.TelegramMessageId}");
```

`WaitForCompletionAsync` returns the saved receipt for `Sent`, `Failed` or `Unknown`, including its topic and any delivery error. It returns immediately for a finished job and throws `KeyNotFoundException` for an unknown ID. A scheduled retry keeps the wait open. Each caller can cancel its own wait while the dispatcher continues delivery. Stopping the bot releases outstanding waits.

Use `EnqueueAndWaitAsync` for the receipt in one call. To keep the job ID if the wait is cancelled, use the two calls above.

Use `EnqueueAndWaitForResultAsync` to save the message as Telegram delivered it. For example, Telegram returns the formatted text and its entities when you send HTML.

```csharp
var report = OutboxMessage.FromText(chatId, "<b>Report ready</b>")
    with { ParseMode = Telegram.Bot.Types.Enums.ParseMode.Html };
var result = await bot.Outbox.EnqueueAndWaitForResultAsync(report, ct);
if (result.Message is { } message)
    await SaveDeliveredMessageAsync(result.Status.Id, message, ct);
```

For `Sent`, `result.Message.Id` matches `result.Status.TelegramMessageId`. For `Failed` or `Unknown`, `result.Message` is null and `result.Status.Error` gives the reason. The full message is available only to this call. A later `GetStatusAsync(result.Status.Id)` returns the stored receipt, including after a restart with LiteDB.

## Pacing and delivery errors

Messages keep submission order within each chat. Other ready chats can send during a chat delay or upload. Defaults are 30 sends per second per bot, one second between sends in a chat, 20 per minute for groups, and four concurrent sends. Configure `MessagesPerSecond`, `ChatInterval`, `GroupMessagesPerMinute`, and `MaxParallelSends` per bot. Negative numeric chat IDs use group pacing by default. Set `IsGroup = false` for a known channel. Direct calls such as `ctx.SendAsync` also consume Telegram capacity. [Telegram Bots FAQ](https://core.telegram.org/bots/faq#my-bot-is-hitting-limits-how-do-i-avoid-this)

The default policy retries a flood-control response, saves its retry time and pauses the bot's queued sends for at least that duration. Other definitive client errors become `Failed`. A lost response or interruption during an issued request becomes `Unknown`, since Telegram may already have accepted the message. LiteDB returns unissued reservations to the queue after a restart. [Telegram Bot API](https://core.telegram.org/bots/api#responseparameters)

```csharp
options.RetryPolicy = error =>
{
    // Opt into a possible duplicate for this notification if the response was lost.
    if (error.Exception is TimeoutException && error.Attempt.Status.Attempts == 1)
        return OutboxDecision.Retry(TimeSpan.FromSeconds(10));
    return OutboxOptions.DefaultRetryPolicy(error);
};
```

A policy can return `Retry(delay)`, `Failed`, or `Unknown`. Telegram's flood-control delay is the minimum even when the policy asks for an earlier retry. After saving a terminal failure, the dispatcher invokes `OnFailedAsync`. Handler exceptions go to `System.Diagnostics.Trace`. Use the saved receipt when an application restart interrupts a callback. A lookup returns `null` for an unknown ID.

To supply another storage backend, implement `IMessageOutboxStore` and register it with `registration.AddOutbox(services => new MyStore(...), Configure)`. Create the initial receipt with `content.CreatePendingStatus(id)` to retain the destination topic. The store owns FIFO reservations, durable receipt updates and upload snapshots. Telegami supplies the dispatcher, pacing and retry policy.
