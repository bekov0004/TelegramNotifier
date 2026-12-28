using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;
using TelegramNotifier.Telegram;

namespace TelegramNotifier.Delivery;

/// <summary>Sends the queue in the background, one message after another, and finishes it when the application stops.</summary>
internal sealed class DeliveryWorker : BackgroundService
{
    private readonly TelegramNotifierOptions _options;
    private readonly DeliveryQueue _queue;
    private readonly TelegramClient _telegram;
    private readonly ILogger<DeliveryWorker> _logger;

    public DeliveryWorker(IOptions<TelegramNotifierOptions> options, DeliveryQueue queue, TelegramClient telegram, ILogger<DeliveryWorker> logger)
        => (_options, _queue, _telegram, _logger) = (options.Value, queue, telegram, logger);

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
                _logger.LogWarning("The application stopped before {Count} Telegram message(s) were sent", _queue.Count + 1);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send Telegram message");
            }

            if (_queue.TakeDroppedCount() is > 0 and var dropped)
                _logger.LogWarning("The Telegram queue was full ({Max}): {Count} message(s) were dropped", _options.MaxQueueSize, dropped);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _queue.Complete();

        // The base class cancels sending at once, so the queue gets its time before that
        if (ExecuteTask is { } sending)
            await Task.WhenAny(sending, Task.Delay(_options.ShutdownTimeout, cancellationToken));

        await base.StopAsync(cancellationToken);
    }
}
