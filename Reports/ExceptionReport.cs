using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;

namespace TelegramNotifier.Reports;

/// <summary>Turns an exception into text. Decides nothing about how it is sent.</summary>
internal sealed class ExceptionReport
{
    private readonly TelegramNotifierOptions _options;

    public ExceptionReport(IOptions<TelegramNotifierOptions> options) => _options = options.Value;

    /// <summary>One line: the time, the application, the exception and the request.</summary>
    public string Caption(Exception ex, HttpContext? context)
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

    /// <summary>Everything known about the exception, as plain text.</summary>
    public string Full(Exception ex, HttpContext? context, Exception? formatterError = null)
    {
        var sb = new StringBuilder();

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
