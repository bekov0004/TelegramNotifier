using TelegramNotifier.Services;

namespace TelegramNotifier.Models;

public class TelegramMessage
{
    public string? Text { get; set; }
    public bool IsFile { get; set; }
    public string? FileContent { get; set; }
    public string? Caption { get; set; }

    // Text without Markdown, sent exactly as it is
    internal bool IsPlainText { get; set; }

    internal LiveCard? Card { get; set; }
    internal long? SilentReplyTo { get; set; }
}