namespace TelegramNotifier.LiveCards;

/// <summary>
/// The cards that still count repeats. A repeat only changes numbers here, so even thousands of
/// exceptions per second add nothing to the queue.
/// </summary>
internal sealed class LiveCardRegistry
{
    private const int MaxCards = 500;

    private readonly object _lock = new();
    private readonly List<LiveCard> _cards = new(); // oldest first

    /// <summary>Counts the error. True when it needs a new card, false when an existing one counted it.</summary>
    public bool Register(string key, Func<LiveCard> create, TimeSpan window, DateTimeOffset now, out LiveCard card)
    {
        lock (_lock)
        {
            RemoveFinished(window, now);

            var existing = _cards.FindLast(c => c.Key == key && now - c.FirstAt < window);
            card = existing ?? create();

            if (existing == null)
            {
                card.FirstAt = now;
                _cards.Add(card);
                if (_cards.Count > MaxCards)
                    _cards.RemoveAt(0);
            }

            card.Count++;
            card.LastAt = now;
            var bucket = (int)((now - card.FirstAt) / window * LiveCard.BucketCount);
            card.Buckets[Math.Clamp(bucket, 0, LiveCard.BucketCount - 1)]++;
            return existing == null;
        }
    }

    public LiveCardState Read(LiveCard card)
    {
        lock (_lock)
            return new LiveCardState(card.Count, card.FirstAt, card.LastAt, (int[])card.Buckets.Clone());
    }

    public void MarkSent(LiveCard card, LiveCardKind kind, long messageId, int shownCount)
    {
        lock (_lock)
        {
            card.Kind = kind;
            card.MessageId = messageId;
            card.ShownCount = shownCount;
        }
    }

    public void MarkShown(LiveCard card, int shownCount)
    {
        lock (_lock)
            card.ShownCount = shownCount;
    }

    /// <summary>The next repeat gets a new card.</summary>
    public void Remove(LiveCard card)
    {
        lock (_lock)
            _cards.Remove(card);
    }

    /// <summary>A card with repeats that the chat does not show yet; the one furthest behind first.</summary>
    public LiveCard? NextOutdated(TimeSpan window, DateTimeOffset now)
    {
        lock (_lock)
        {
            RemoveFinished(window, now);
            return _cards.Where(IsOutdated).OrderByDescending(c => c.Count - c.ShownCount).FirstOrDefault();
        }
    }

    private static bool IsOutdated(LiveCard card) => card.Kind != LiveCardKind.None && card.Count != card.ShownCount;

    // An expired card stays until the chat shows its last count, but not forever
    private void RemoveFinished(TimeSpan window, DateTimeOffset now)
        => _cards.RemoveAll(c => now - c.FirstAt >= window && (!IsOutdated(c) || now - c.FirstAt >= window * 2));
}
