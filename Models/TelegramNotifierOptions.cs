using Microsoft.AspNetCore.Http;

namespace TelegramNotifier.Models;

public class TelegramNotifierOptions
{
    /// <summary>The name of the library's HttpClient, for example to add a proxy: <c>services.AddHttpClient(TelegramNotifierOptions.HttpClientName)</c>.</summary>
    public const string HttpClientName = "TelegramBackgroundWorker"; // the name before 3.0, which applications may already use

    public string BotToken { get; set; } = null!;
    public string ChatId { get; set; } = null!;
    public int? MessageThreadId { get; set; }
    public bool Enabled { get; set; } = true;
    public int MaxRetryCount { get; set; } = 3;

    /// <summary>How many messages may wait. When Telegram is unreachable and the queue is full, new messages are dropped and the log says how many.</summary>
    public int MaxQueueSize { get; set; } = 1000;

    /// <summary>How long a stopping application waits for the queue to be sent. The host's own shutdown timeout also applies.</summary>
    public TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromSeconds(5);

    public string? ApplicationName { get; set; }
    public string? EnvironmentName { get; set; }

    public Func<Exception, HttpContext?, string>? ExceptionFormatter { get; set; }

    public ICollection<Type> ExcludedExceptionTypes { get; set; } = new List<Type>();
    public TimeSpan DuplicateThrottleWindow { get; set; } = TimeSpan.Zero;

    /// <summary>
    /// One card per error that counts its repeats, instead of a message for each of them:
    /// an HTML widget in a private chat, a rich message in groups and channels.
    /// Replaces <see cref="DuplicateThrottleWindow"/> and <see cref="ExceptionFormatter"/> for exceptions.
    /// </summary>
    public bool UseLiveCards { get; set; }

    /// <summary>How long a card counts repeats. After that the same error gets a new card, with a notification.</summary>
    public TimeSpan LiveCardWindow { get; set; } = TimeSpan.FromHours(1);

    // An edit counts as a sent message, and a group accepts 20 of them per minute
    internal TimeSpan LiveCardUpdateInterval { get; set; } = TimeSpan.FromSeconds(5);

    public bool IsExceptionExcluded(Exception ex)
        => ExcludedExceptionTypes.Any(t => t.IsAssignableFrom(ex.GetType()));
}
