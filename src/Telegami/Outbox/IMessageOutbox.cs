using Telegram.Bot.Types;

namespace Telegami.Outbox;

/// <summary>Accepts messages for one bot and exposes their delivery status.</summary>
public interface IMessageOutbox
{
    /// <summary>Copy the message and any upload into storage and return the new job ID.</summary>
    Task<Guid> EnqueueAsync(OutboxMessage message, CancellationToken cancellationToken = default);
    /// <summary>Look up the delivery receipt. Returns null for a job outside this bot's store.</summary>
    Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Wait for the saved Sent, Failed or Unknown receipt. Cancelling the wait leaves the job queued.</summary>
    /// <exception cref="KeyNotFoundException">The job is absent from this bot's store.</exception>
    async Task<OutboxStatus> WaitForCompletionAsync(Guid id, CancellationToken ct = default)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var status = await GetStatusAsync(id, ct).ConfigureAwait(false)
                ?? throw new KeyNotFoundException($"Outbox job '{id}' was not found.");
            if (status.IsTerminal) return status;
            await Task.Delay(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
        }
    }

    /// <summary>Enqueue one message and wait for its terminal receipt. Once accepted, the job survives caller cancellation.</summary>
    async Task<OutboxStatus> EnqueueAndWaitAsync(OutboxMessage message, CancellationToken ct = default)
    {
        var id = await EnqueueAsync(message, ct).ConfigureAwait(false);
        return await WaitForCompletionAsync(id, ct).ConfigureAwait(false);
    }

    /// <summary>Enqueue one message and wait for its saved terminal receipt and Telegram response.
    /// Cancelling the wait after acceptance leaves delivery running.</summary>
    /// <exception cref="NotSupportedException">This implementation does not supply Telegram responses.</exception>
    Task<OutboxSendResult> EnqueueAndWaitForResultAsync(OutboxMessage message, CancellationToken ct = default)
        => Task.FromException<OutboxSendResult>(new NotSupportedException("This outbox does not supply Telegram responses."));
}

/// <summary>Terminal delivery receipt and the original Telegram response for this call.</summary>
/// <param name="Status">The saved Sent, Failed or Unknown receipt.</param>
/// <param name="Message">The message returned by Telegram for Sent, or null for Failed or Unknown.</param>
public sealed record OutboxSendResult(OutboxStatus Status, Message? Message);

/// <summary>Current delivery state of an accepted job.</summary>
public enum OutboxState
{
    /// <summary>Waiting its turn or awaiting a scheduled retry.</summary>
    Pending,
    /// <summary>Claimed by the dispatcher and waiting to issue its request.</summary>
    Reserved,
    /// <summary>The request is being issued to Telegram.</summary>
    Sending,
    /// <summary>Telegram acknowledged delivery and returned a message ID.</summary>
    Sent,
    /// <summary>The attempt ended with a terminal error.</summary>
    Failed,
    /// <summary>The message may have been accepted. Automatic dispatch has stopped.</summary>
    Unknown
}

/// <summary>Saved delivery receipt. Attempts counts reservations, including an interrupted send.</summary>
public sealed record OutboxStatus(Guid Id, long ChatId, OutboxState State = OutboxState.Pending,
    int Attempts = 0, DateTimeOffset? NextAttemptAt = null, int? TelegramMessageId = null, string? Error = null,
    int? TelegramErrorCode = null)
{
    /// <inheritdoc cref="OutboxMessage.MessageThreadId"/>
    public int? MessageThreadId { get; init; }
    /// <inheritdoc cref="OutboxMessage.DirectMessagesTopicId"/>
    public long? DirectMessagesTopicId { get; init; }
    internal bool IsTerminal => State is OutboxState.Sent or OutboxState.Failed or OutboxState.Unknown;
}

/// <summary>A reserved attempt and the immutable payload to send.</summary>
public sealed record OutboxAttempt(OutboxStatus Status, OutboxContent Content);

/// <summary>Either a reserved chat head, its earliest retry time, or an empty chat.</summary>
public sealed record OutboxReservation(OutboxAttempt? Attempt = null, DateTimeOffset? RetryAt = null);

/// <summary>State needed to resume dispatch after exclusive access to a bot's store is acquired.</summary>
public sealed record OutboxRecovery(IReadOnlyCollection<long> PendingChats,
    IReadOnlyCollection<OutboxStatus> Interrupted, DateTimeOffset? PausedUntil);

/// <summary>Storage for one bot and one dispatcher. Implementations must support concurrent producers and sends.</summary>
public interface IMessageOutboxStore
{
    /// <summary>Copy the optional upload before publishing the entry in FIFO order. The caller owns the stream.</summary>
    Task EnqueueAsync(Guid id, OutboxContent content, Stream? upload, CancellationToken ct);
    /// <summary>Read a job's most recently persisted receipt, or null when absent.</summary>
    Task<OutboxStatus?> GetStatusAsync(Guid id, CancellationToken ct);
    /// <summary>Release unissued reservations, mark interrupted sends Unknown and return pending chats and the saved pause.</summary>
    Task<OutboxRecovery> RecoverAsync(CancellationToken ct);
    /// <summary>Atomically reserve only the oldest unfinished entry in this chat when due, incrementing its attempt count.</summary>
    Task<OutboxReservation> ReserveAsync(long chatId, DateTimeOffset now, CancellationToken ct);
    /// <summary>Open a fresh stream for a reserved upload. The dispatcher disposes it.</summary>
    Task<Stream> OpenAttachmentAsync(Guid id, CancellationToken ct);
    /// <summary>Mark a reservation Sending immediately before the API call, or save its result or retry.
    /// Atomically extend the optional bot-wide pause. Repeating the same save is safe.</summary>
    Task SaveAsync(OutboxStatus status, DateTimeOffset? pausedUntil, CancellationToken ct);
}
