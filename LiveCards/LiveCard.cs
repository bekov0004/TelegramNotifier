namespace TelegramNotifier.LiveCards;

internal enum LiveCardKind
{
    /// <summary>Not sent yet, or sent in a form that cannot be updated.</summary>
    None,
    Widget,
    RichMessage
}

/// <summary>One error in the chat. Repeats change the counters; everything else stays as it was the first time.</summary>
internal sealed class LiveCard
{
    public const int BucketCount = 24;

    public string Key { get; init; } = "";
    public string Type { get; init; } = "";
    public string Message { get; init; } = "";
    public string Source { get; init; } = "";
    public string Caption { get; init; } = "";
    public string Report { get; init; } = "";
    public IReadOnlyList<string> Frames { get; init; } = Array.Empty<string>();

    // Set and read by LiveCardRegistry under its lock
    public DateTimeOffset FirstAt { get; set; }
    public DateTimeOffset LastAt { get; set; }
    public int Count { get; set; }
    public int[] Buckets { get; } = new int[BucketCount];
    public int ShownCount { get; set; }
    public LiveCardKind Kind { get; set; }
    public long MessageId { get; set; }
}

/// <summary>The counters at one moment.</summary>
internal sealed record LiveCardState(int Count, DateTimeOffset FirstAt, DateTimeOffset LastAt, int[] Buckets);
