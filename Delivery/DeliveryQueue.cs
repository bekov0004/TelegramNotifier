using System.Threading.Channels;

namespace TelegramNotifier.Delivery;

/// <summary>Separates the application, which only adds, from <see cref="DeliveryWorker"/>, which sends.</summary>
internal sealed class DeliveryQueue
{
    private readonly Channel<IDelivery> _channel = Channel.CreateUnbounded<IDelivery>();

    public ValueTask AddAsync(IDelivery delivery) => _channel.Writer.WriteAsync(delivery);

    public IAsyncEnumerable<IDelivery> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
