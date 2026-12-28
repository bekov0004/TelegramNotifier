namespace TelegramNotifier.Telegram;

/// <summary>One call of the Bot API. The chat id and the token are added by <see cref="TelegramClient"/>.</summary>
internal sealed class TelegramRequest
{
    public TelegramRequest(string method) => Method = method;

    public string Method { get; }
    public Dictionary<string, string> Fields { get; init; } = new();
    public TelegramFile? File { get; init; }

    /// <summary>New messages go to the configured forum topic; edits must not name it.</summary>
    public bool IsNewMessage { get; init; } = true;

    /// <summary>Refusals the caller has an answer to. They are not logged as errors.</summary>
    public Func<TelegramResult, bool> IsExpectedRefusal { get; init; } = _ => false;
}

internal sealed record TelegramFile(string Name, string Content);
