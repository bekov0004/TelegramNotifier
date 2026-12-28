using TelegramNotifier.Delivery;
using TelegramNotifier.Telegram;

namespace TelegramNotifier.LiveCards;

/// <summary>Sends a new card in the best form the chat accepts: a widget, a rich message or the ordinary report.</summary>
internal sealed class LiveCardDelivery : IDelivery
{
    private readonly LiveCard _card;
    private readonly LiveCardRegistry _registry;
    private readonly bool _isPrivateChat;

    public LiveCardDelivery(LiveCard card, LiveCardRegistry registry, bool isPrivateChat)
        => (_card, _registry, _isPrivateChat) = (card, registry, isPrivateChat);

    /// <summary>The next repeat gets a card of its own; otherwise the error would stay silent until the window ends.</summary>
    public void OnDropped() => _registry.Remove(_card);

    public async Task SendAsync(TelegramClient telegram, CancellationToken ct)
    {
        var state = _registry.Read(_card);

        // Telegram accepts widgets in private chats only
        if (_isPrivateChat && LiveCardWidget.Html(_card) is { } widget)
        {
            var isDone = await TrySendAsync(LiveCardKind.Widget, "sendWidget", new()
            {
                ["html"] = widget,
                ["chat_data"] = LiveCardWidget.Data(state),
                ["caption"] = _card.Caption
            }, attachReport: true);

            if (isDone)
                return;
        }

        if (await TrySendAsync(LiveCardKind.RichMessage, "sendRichMessage",
                new() { ["rich_message"] = LiveCardRichMessage.Json(_card, state) },
                attachReport: !LiveCardRichMessage.HasFullReport(_card)))
            return;

        // Telegram refused both: the ordinary report. Its repeats are counted but not shown.
        await TextDelivery.Create(_card.Report, _card.Caption, isMarkdown: false).SendAsync(telegram, ct);

        // False when Telegram refused this form and the next one should be tried
        async Task<bool> TrySendAsync(LiveCardKind kind, string method, Dictionary<string, string> fields, bool attachReport)
        {
            var result = await telegram.SendAsync(new TelegramRequest(method) { Fields = fields, IsExpectedRefusal = _ => true }, ct);

            if (result.IsRejected)
                return false;

            if (!result.IsSuccess)
            {
                _registry.Remove(_card); // not delivered: let the next repeat try again
                return true;
            }

            if (result.MessageId is { } messageId)
                _registry.MarkSent(_card, kind, messageId, state.Count);

            if (attachReport)
                await new FileDelivery(_card.Report, "Full report") { SilentReplyTo = result.MessageId }.SendAsync(telegram, ct);

            return true;
        }
    }
}
