using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TelegramNotifier.Telegram;

namespace TelegramNotifier.Delivery;

/// <summary>Sends the queue in the background, one message after another.</summary>
internal sealed class DeliveryWorker : BackgroundService
{
    private readonly DeliveryQueue _queue;
    private readonly TelegramClient _telegram;
    private readonly ILogger<DeliveryWorker> _logger;

    public DeliveryWorker(DeliveryQueue queue, TelegramClient telegram, ILogger<DeliveryWorker> logger)
        => (_queue, _telegram, _logger) = (queue, telegram, logger);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var delivery in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await delivery.SendAsync(_telegram, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send Telegram message");
            }
        }
    }
}
