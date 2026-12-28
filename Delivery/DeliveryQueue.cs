using System.Threading.Channels;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;

namespace TelegramNotifier.Delivery;

/// <summary>
/// Separates the application, which only adds, from <see cref="DeliveryWorker"/>, which sends.
/// Adding never waits. A full queue keeps what it has: the first errors usually show the cause.
/// </summary>
internal sealed class DeliveryQueue
{
    private readonly Channel<IDelivery> _channel;
    private int _dropped;

    public DeliveryQueue(IOptions<TelegramNotifierOptions> options)
        => _channel = Channel.CreateBounded<IDelivery>(
            new BoundedChannelOptions(options.Value.MaxQueueSize) { FullMode = BoundedChannelFullMode.DropWrite }, Drop);

    public int Count => _channel.Reader.Count;

    public void Add(IDelivery delivery)
    {
        if (!_channel.Writer.TryWrite(delivery)) // only after Complete; a full queue calls Drop itself
            Drop(delivery);
    }

    /// <summary>Nothing more is accepted. Reading ends when the queue is empty.</summary>
    public void Complete() => _channel.Writer.TryComplete();

    public IAsyncEnumerable<IDelivery> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);

    /// <summary>How many were dropped since the last call.</summary>
    public int TakeDroppedCount() => Interlocked.Exchange(ref _dropped, 0);

    private void Drop(IDelivery delivery)
    {
        Interlocked.Increment(ref _dropped);
        delivery.OnDropped();
    }
}
