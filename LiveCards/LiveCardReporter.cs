using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TelegramNotifier.Delivery;
using TelegramNotifier.Models;
using TelegramNotifier.Reports;

namespace TelegramNotifier.LiveCards;

/// <summary>Takes an exception: a new error gets a card, a repeat is only counted.</summary>
internal sealed class LiveCardReporter
{
    private readonly TelegramNotifierOptions _options;
    private readonly LiveCardRegistry _registry;
    private readonly DeliveryQueue _queue;
    private readonly ExceptionReport _report;

    public LiveCardReporter(IOptions<TelegramNotifierOptions> options, LiveCardRegistry registry, DeliveryQueue queue, ExceptionReport report)
        => (_options, _registry, _queue, _report) = (options.Value, registry, queue, report);

    public async Task ReportAsync(Exception ex, HttpContext? context)
    {
        var frames = StackFrames.Shorten(ex.StackTrace);

        // The same error is the same type thrown at the same place: messages often contain an id
        var key = $"{ex.GetType().FullName}|{(frames.Count > 0 ? frames[0] : ex.Message)}";

        if (_registry.Register(key, () => CreateCard(key, ex, context, frames), _options.LiveCardWindow, DateTimeOffset.UtcNow, out var card))
            await _queue.AddAsync(new LiveCardDelivery(card, _registry, IsPrivateChat(_options.ChatId)));
    }

    private LiveCard CreateCard(string key, Exception ex, HttpContext? context, IReadOnlyList<string> frames)
    {
        var type = ex.GetType().Name;
        var route = context == null ? null : $"{context.Request.Method} {context.Request.Path}";
        var source = Join(_options.ApplicationName, _options.EnvironmentName, route);

        return new LiveCard
        {
            Key = key,
            Type = type,
            Message = ex.Message,
            Source = source,
            Caption = LiveCardText.Cut(Join($"🔴 {type}", source), 200),
            Report = _report.Full(ex, context),
            Frames = frames
        };
    }

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

    // Groups and channels have a negative id or a @name
    private static bool IsPrivateChat(string chatId) => long.TryParse(chatId, out var id) && id > 0;
}
