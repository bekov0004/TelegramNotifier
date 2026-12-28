using TelegramNotifier.Telegram;

namespace TelegramNotifier.Delivery;

/// <summary>
/// Something that waits in the queue and knows how to send itself.
/// A new kind of message is a new class here; the queue and the worker stay as they are.
/// </summary>
internal interface IDelivery
{
    Task SendAsync(TelegramClient telegram, CancellationToken ct);

    /// <summary>Called instead of <see cref="SendAsync"/> when the queue has no room for it.</summary>
    void OnDropped() { }
}
