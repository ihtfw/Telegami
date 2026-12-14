using Telegram.Bot.Exceptions;

namespace Telegami.Outbox;

/// <summary>Failed attempt and the exception supplied to the retry policy.</summary>
public sealed record OutboxError(OutboxAttempt Attempt, Exception Exception);

/// <summary>The retry policy can return Retry, Failed or Unknown.</summary>
public sealed record OutboxDecision
{
    private OutboxDecision(OutboxState state, TimeSpan delay = default) => (State, Delay) = (state, delay);
    /// <summary>The job state to persist.</summary>
    public OutboxState State { get; }
    /// <summary>Minimum wait requested by the policy.</summary>
    public TimeSpan Delay { get; }
    /// <summary>Schedule a later attempt, observing the server's minimum delay.</summary>
    public static OutboxDecision Retry(TimeSpan delay) => delay >= TimeSpan.Zero
        ? new(OutboxState.Pending, delay) : throw new ArgumentOutOfRangeException(nameof(delay));
    /// <summary>Record a terminal failure.</summary>
    public static OutboxDecision Failed { get; } = new(OutboxState.Failed);
    /// <summary>Stop with an uncertain delivery outcome.</summary>
    public static OutboxDecision Unknown { get; } = new(OutboxState.Unknown);
}

/// <summary>Dispatcher settings scoped to a bot registration.</summary>
public sealed class OutboxOptions
{
    /// <summary>Maximum paced request starts per second across this bot's queue.</summary>
    public int MessagesPerSecond { get; set; } = 30;
    /// <summary>Minimum interval between request starts in a single chat.</summary>
    public TimeSpan ChatInterval { get; set; } = TimeSpan.FromSeconds(1);
    /// <summary>Maximum paced request starts per minute in each group.</summary>
    public int GroupMessagesPerMinute { get; set; } = 20;
    /// <summary>Maximum number of different chats with active attempts.</summary>
    public int MaxParallelSends { get; set; } = 4;
    /// <summary>Clock for pacing, retry deadlines and timers.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;
    /// <summary>Select the outcome of an attempt that raised an exception.</summary>
    public Func<OutboxError, OutboxDecision> RetryPolicy { get; set; } = DefaultRetryPolicy;
    /// <summary>Invoked after persisting a Failed or Unknown receipt. May run concurrently for different chats.</summary>
    public Func<OutboxStatus, Task>? OnFailedAsync { get; set; }

    /// <summary>Retry flood control, fail explicit rejections and retain uncertain outcomes for the application.</summary>
    public static OutboxDecision DefaultRetryPolicy(OutboxError error) => error.Exception switch
    {
        _ when error.Attempt.Status.State == OutboxState.Reserved => OutboxDecision.Failed,
        ApiRequestException { ErrorCode: 429 } api => OutboxDecision.Retry(TimeSpan.FromSeconds(Math.Max(1, api.Parameters?.RetryAfter ?? 1))),
        ApiRequestException { ErrorCode: >= 400 and < 500 } => OutboxDecision.Failed,
        _ => OutboxDecision.Unknown
    };

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MessagesPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(GroupMessagesPerMinute);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxParallelSends);
        ArgumentOutOfRangeException.ThrowIfLessThan(ChatInterval, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(Clock);
        ArgumentNullException.ThrowIfNull(RetryPolicy);
    }
}
