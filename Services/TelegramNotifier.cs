using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;

namespace TelegramNotifier.Services;

public class TelegramNotifier : ITelegramNotifier
{
    private readonly TelegramNotifierOptions _options;
    private readonly TelegramNotifierQueue _queue;
    private readonly TelegramNotifierThrottle _throttle;

    private const int FILE_THRESHOLD = 2000;

    public TelegramNotifier(
        IOptions<TelegramNotifierOptions> options,
        TelegramNotifierQueue queue,
        TelegramNotifierThrottle throttle)
    {
        _options = options.Value;
        _queue = queue;
        _throttle = throttle;
    }

    public async Task SendExceptionAsync(Exception ex, HttpContext? context = null)
    {
        if (!_options.Enabled) return;
        if (_options.IsExceptionExcluded(ex)) return;

        if (_options.UseLiveCards)
        {
            await SendLiveCardAsync(ex, context);
            return;
        }

        if (_throttle.IsDuplicate(ex)) return;

        var caption = BuildExceptionCaption(ex, context);
        var formatted = FormatException(ex, context, out var formatterError);

        // Only a custom formatter may use Markdown; in the default report "_" or "*" are just characters
        if (formatted != null)
            await ProcessAsync(formatted, caption);
        else
            await ProcessAsync(BuildExceptionFile(ex, context, formatterError), caption, isPlainText: true);
    }

    public async Task SendMessageAsync(string message, LogLevel level = LogLevel.Information)
    {
        if (!_options.Enabled) return;
        if (string.IsNullOrWhiteSpace(message)) return;

        var prefix = GetLevelPrefix(level);
        await ProcessAsync($"{prefix} {message}", null);
    }

    private async Task SendLiveCardAsync(Exception ex, HttpContext? context)
    {
        var frames = LiveCardRenderer.ShortFrames(ex.StackTrace);
        var type = ex.GetType();

        // The same error is the same type thrown at the same place: messages often contain an id
        var key = $"{type.FullName}|{(frames.Count > 0 ? frames[0] : ex.Message)}";

        LiveCard Create()
        {
            var route = context == null ? null : $"{context.Request.Method} {context.Request.Path}";
            var source = string.Join(" · ", new[] { _options.ApplicationName, _options.EnvironmentName, route }
                .Where(s => !string.IsNullOrEmpty(s)));
            return new LiveCard
            {
                Key = key,
                Type = type.Name,
                Message = ex.Message,
                Source = source,
                Caption = LiveCardRenderer.Cut(string.Join(" · ", new[] { $"🔴 {type.Name}", source }.Where(s => s != "")), 200),
                Report = BuildExceptionFile(ex, context, null),
                Frames = frames
            };
        }

        if (_queue.LiveCards.Register(key, Create, _options.LiveCardWindow, DateTimeOffset.UtcNow, out var card))
            await _queue.EnqueueAsync(new TelegramMessage { Card = card });
    }

    // A broken formatter must not hide the exception it was given
    private string? FormatException(Exception ex, HttpContext? context, out Exception? formatterError)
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

    private async Task ProcessAsync(string content, string? caption, bool isPlainText = false)
    {
        if (!_options.Enabled) return;
        if (string.IsNullOrWhiteSpace(content)) return;

        if (content.Length > FILE_THRESHOLD)
        {
            await _queue.EnqueueAsync(new TelegramMessage
            {
                IsFile = true,
                Caption = caption,
                FileContent = content
            });
        }
        else
        {
            await _queue.EnqueueAsync(new TelegramMessage
            {
                IsFile = false,
                Text = content,
                IsPlainText = isPlainText
            });
        }
    }
    
    
    private string BuildExceptionCaption(Exception ex, HttpContext? context)
    {
        var parts = new List<string>
        {
            DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
        };

        if (!string.IsNullOrEmpty(_options.ApplicationName))
            parts.Add(_options.ApplicationName);

        if (!string.IsNullOrEmpty(_options.EnvironmentName))
            parts.Add(_options.EnvironmentName);

        parts.Add(ex.GetType().Name);

        if (context != null)
            parts.Add($"{context.Request.Method} {context.Request.Path}");

        return string.Join(" | ", parts);
    }

    private string BuildExceptionFile(Exception ex, HttpContext? context, Exception? formatterError)
    {
        var sb = new System.Text.StringBuilder();

        sb.AppendLine("========== EXCEPTION REPORT ==========");
        sb.AppendLine($"Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}");

        if (!string.IsNullOrEmpty(_options.ApplicationName))
            sb.AppendLine($"App:  {_options.ApplicationName}");

        if (!string.IsNullOrEmpty(_options.EnvironmentName))
            sb.AppendLine($"Env:  {_options.EnvironmentName}");

        sb.AppendLine();

        sb.AppendLine("---- SUMMARY ----");
        sb.AppendLine($"{ex.GetType().Name}: {ex.Message}");
        sb.AppendLine();

        if (context != null)
        {
            sb.AppendLine("---- REQUEST ----");
            sb.AppendLine($"Path: {context.Request.Path}");
            sb.AppendLine($"Method: {context.Request.Method}");
            sb.AppendLine();
        }

        sb.AppendLine("---- STACKTRACE ----");
        sb.AppendLine(ex.StackTrace);

        if (ex.InnerException != null)
        {
            sb.AppendLine();
            sb.AppendLine("---- INNER EXCEPTION ----");
            sb.AppendLine(ex.InnerException.ToString());
        }

        if (formatterError != null)
        {
            sb.AppendLine();
            sb.AppendLine("---- EXCEPTION FORMATTER FAILED ----");
            sb.AppendLine($"{formatterError.GetType().Name}: {formatterError.Message}");
        }

        sb.AppendLine();
        sb.AppendLine("========== END ==========");

        return sb.ToString();
    }
}