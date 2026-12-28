using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;
using TelegramNotifier.Telegram;

namespace TelegramNotifier.LiveCards;

/// <summary>Shows the repeats in the chat. One edit per interval for all cards together, however many errors there are.</summary>
internal sealed class LiveCardUpdater : BackgroundService
{
    private readonly TelegramNotifierOptions _options;
    private readonly LiveCardRegistry _registry;
    private readonly TelegramClient _telegram;
    private readonly ILogger<LiveCardUpdater> _logger;

    public LiveCardUpdater(IOptions<TelegramNotifierOptions> options, LiveCardRegistry registry, TelegramClient telegram, ILogger<LiveCardUpdater> logger)
        => (_options, _registry, _telegram, _logger) = (options.Value, registry, telegram, logger);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.UseLiveCards)
            return;

        using var timer = new PeriodicTimer(_options.LiveCardUpdateInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                if (_registry.NextOutdated(_options.LiveCardWindow, DateTimeOffset.UtcNow) is { } card)
                    await UpdateAsync(card, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update a Telegram card");
            }
        }
    }

    private async Task UpdateAsync(LiveCard card, CancellationToken ct)
    {
        var state = _registry.Read(card);
        var (method, field, value) = card.Kind == LiveCardKind.Widget
            ? ("editMessageWidgetData", "chat_data", LiveCardWidget.Data(state))
            : ("editMessageText", "rich_message", LiveCardRichMessage.Json(card, state));

        var result = await _telegram.SendAsync(new TelegramRequest(method)
        {
            Fields = { ["message_id"] = card.MessageId.ToString(), [field] = value },
            IsNewMessage = false,
            IsExpectedRefusal = _ => true
        }, ct);

        if (result.IsSuccess || result.IsNotModified)
            _registry.MarkShown(card, state.Count);
        else if (result.IsMessageMissing)
            _registry.Remove(card); // deleted in the chat: the next repeat gets a new card
        else if (result.IsRejected)
            _registry.MarkSent(card, LiveCardKind.None, 0, state.Count); // cannot be updated, do not keep trying
    }
}
