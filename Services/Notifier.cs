using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramNotifier.Delivery;
using TelegramNotifier.LiveCards;
using TelegramNotifier.Models;
using TelegramNotifier.Reports;

namespace TelegramNotifier.Services;

/// <summary>Decides what is sent and in which form. Sending itself happens later, in <see cref="DeliveryWorker"/>.</summary>
internal sealed class Notifier : ITelegramNotifier
{
    private readonly TelegramNotifierOptions _options;
    private readonly DeliveryQueue _queue;
    private readonly DuplicateThrottle _throttle;
    private readonly ExceptionReport _report;
    private readonly LiveCardReporter _liveCards;

    public Notifier(
        IOptions<TelegramNotifierOptions> options,
        DeliveryQueue queue,
        DuplicateThrottle throttle,
        ExceptionReport report,
        LiveCardReporter liveCards)
    {
        _options = options.Value;
        _queue = queue;
        _throttle = throttle;
        _report = report;
        _liveCards = liveCards;
    }

    public Task SendMessageAsync(string message, LogLevel level = LogLevel.Information)
    {
        if (!_options.Enabled || string.IsNullOrWhiteSpace(message)) return Task.CompletedTask;

        _queue.Add(TextDelivery.Create($"{GetLevelPrefix(level)} {message}", caption: null, isMarkdown: true));
        return Task.CompletedTask;
    }

    public Task SendExceptionAsync(Exception ex, HttpContext? context = null)
    {
        if (!_options.Enabled || _options.IsExceptionExcluded(ex)) return Task.CompletedTask;

        if (_options.UseLiveCards)
            _liveCards.Report(ex, context);
        else if (!_throttle.IsDuplicate(ex))
            SendReport(ex, context);

        return Task.CompletedTask;
    }

    private void SendReport(Exception ex, HttpContext? context)
    {
        var custom = FormatWithOptions(ex, context, out var formatterError);
        var text = custom ?? _report.Full(ex, context, formatterError);
        if (string.IsNullOrWhiteSpace(text)) return;

        // Only a custom formatter may use Markdown; in the default report "_" or "*" are just characters
        _queue.Add(TextDelivery.Create(text, _report.Caption(ex, context), isMarkdown: custom != null));
    }

    // A broken formatter must not hide the exception it was given
    private string? FormatWithOptions(Exception ex, HttpContext? context, out Exception? formatterError)
    {
        formatterError = null;
        try
        {
            return _options.ExceptionFormatter?.Invoke(ex, context);
        }
        catch (Exception error)
        {
            formatterError = error;
            return null;
        }
    }

    private static string GetLevelPrefix(LogLevel level) => level switch
    {
        LogLevel.Trace       => "⬜ `[TRACE]`",
        LogLevel.Debug       => "🔵 `[DEBUG]`",
        LogLevel.Information => "🟢 `[INFO]`",
        LogLevel.Warning     => "🟡 `[WARN]`",
        LogLevel.Error       => "🔴 `[ERROR]`",
        LogLevel.Critical    => "🚨 `[CRIT]`",
        _                    => "`[LOG]`"
    };
}
