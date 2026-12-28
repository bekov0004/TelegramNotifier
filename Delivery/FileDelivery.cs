using System.Text.Json;
using TelegramNotifier.Telegram;

namespace TelegramNotifier.Delivery;

internal sealed class FileDelivery : IDelivery
{
    private readonly string _content;
    private readonly string? _caption;

    public FileDelivery(string content, string? caption) => (_content, _caption) = (content, caption);

    /// <summary>The message this file belongs to. A reply does not notify again.</summary>
    public long? SilentReplyTo { get; init; }

    public Task SendAsync(TelegramClient telegram, CancellationToken ct)
    {
        // No parse_mode: the caption contains type names and paths, not Markdown
        var fields = new Dictionary<string, string> { ["caption"] = _caption ?? "Log" };

        if (SilentReplyTo is { } messageId)
        {
            fields["reply_parameters"] = JsonSerializer.Serialize(new { message_id = messageId });
            fields["disable_notification"] = "true";
        }

        return telegram.SendAsync(new TelegramRequest("sendDocument")
        {
            Fields = fields,
            File = new TelegramFile($"log-{DateTime.UtcNow:yyyyMMdd-HHmmss}.txt", _content)
        }, ct);
    }
}
