using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;

namespace TelegramNotifier.Services;

public class TelegramBackgroundWorker : BackgroundService
{
    private readonly TelegramNotifierOptions _options;
    private readonly HttpClient _httpClient;
    private readonly TelegramNotifierQueue _queue;
    private readonly ILogger<TelegramBackgroundWorker> _logger;

    public TelegramBackgroundWorker(
        TelegramNotifierQueue queue,
        IOptions<TelegramNotifierOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<TelegramBackgroundWorker> logger)
    {
        _queue = queue;
        _options = options.Value;
        _httpClient = httpClientFactory.CreateClient(nameof(TelegramBackgroundWorker));
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => _options.UseLiveCards
            ? Task.WhenAll(SendQueueAsync(stoppingToken), UpdateLiveCardsAsync(stoppingToken))
            : SendQueueAsync(stoppingToken);

    private async Task SendQueueAsync(CancellationToken stoppingToken)
    {
        await foreach (var msg in _queue.DequeueAsync(stoppingToken))
        {
            try
            {
                if (msg.Card != null)
                    await SendLiveCardAsync(msg.Card, stoppingToken);
                else if (msg.IsFile)
                    await SendFileAsync(msg, stoppingToken);
                else
                    await SendTextAsync(msg, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send Telegram message");
            }
        }
    }

    private async Task SendLiveCardAsync(LiveCard card, CancellationToken ct)
    {
        var state = _queue.LiveCards.Read(card);

        // Telegram accepts widgets in private chats only; those have a positive id
        var isPrivateChat = long.TryParse(_options.ChatId, out var chatId) && chatId > 0;
        var widget = isPrivateChat ? LiveCardRenderer.Widget(card) : null;

        if (widget != null)
        {
            var result = await CallAsync("sendWidget", new()
            {
                ["html"] = widget,
                ["chat_data"] = LiveCardRenderer.WidgetData(state),
                ["caption"] = card.Caption
            }, ct, isTopicMessage: true);

            if (await FinishAsync(result, LiveCardKind.Widget, attachReport: true))
                return;
        }

        var rich = await CallAsync("sendRichMessage", new() { ["rich_message"] = LiveCardRenderer.RichMessage(card, state) }, ct, isTopicMessage: true);
        if (await FinishAsync(rich, LiveCardKind.RichMessage, attachReport: !LiveCardRenderer.RichMessageHasFullReport(card)))
            return;

        // Telegram refused both: the ordinary report. Its repeats are counted but not shown.
        if (card.Report.Length > 2000)
            await SendFileAsync(new TelegramMessage { FileContent = card.Report, Caption = card.Caption }, ct);
        else
            await SendTextAsync(new TelegramMessage { Text = card.Report, IsPlainText = true }, ct);

        // True when there is nothing more to try
        async Task<bool> FinishAsync(ApiResult result, LiveCardKind kind, bool attachReport)
        {
            if (result.IsRejected)
                return false;

            if (!result.IsSuccess)
            {
                _queue.LiveCards.Remove(card); // not delivered: let the next repeat try again
                return true;
            }

            if (result.MessageId is { } messageId)
                _queue.LiveCards.MarkSent(card, kind, messageId, state.Count);

            if (attachReport)
                await SendFileAsync(new TelegramMessage { FileContent = card.Report, Caption = "Full report", SilentReplyTo = result.MessageId }, ct);

            return true;
        }
    }

    // One edit per interval for all cards together, however many errors there are
    private async Task UpdateLiveCardsAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_options.LiveCardUpdateInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                if (_queue.LiveCards.NextOutdated(_options.LiveCardWindow, DateTimeOffset.UtcNow) is { } card)
                    await UpdateLiveCardAsync(card, stoppingToken);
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

    private async Task UpdateLiveCardAsync(LiveCard card, CancellationToken ct)
    {
        var state = _queue.LiveCards.Read(card);
        var messageId = card.MessageId.ToString();

        var result = card.Kind == LiveCardKind.Widget
            ? await CallAsync("editMessageWidgetData", new() { ["message_id"] = messageId, ["chat_data"] = LiveCardRenderer.WidgetData(state) }, ct)
            : await CallAsync("editMessageText", new() { ["message_id"] = messageId, ["rich_message"] = LiveCardRenderer.RichMessage(card, state) }, ct);

        if (result.IsSuccess || result.Body.Contains("message is not modified", StringComparison.OrdinalIgnoreCase))
            _queue.LiveCards.MarkShown(card, state.Count);
        else if (result.Body.Contains("not found", StringComparison.OrdinalIgnoreCase))
            _queue.LiveCards.Remove(card); // deleted in the chat: the next repeat gets a new card
        else if (result.IsRejected)
            _queue.LiveCards.MarkSent(card, LiveCardKind.None, 0, state.Count); // cannot be updated, do not keep trying
    }

    private Task<ApiResult> CallAsync(string method, Dictionary<string, string> fields, CancellationToken ct, bool isTopicMessage = false)
    {
        var url = $"https://api.telegram.org/bot{_options.BotToken}/{method}";

        return SendWithRetryAsync(method, async innerCt =>
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(_options.ChatId), "chat_id");

            if (isTopicMessage && _options.MessageThreadId.HasValue)
                form.Add(new StringContent(_options.MessageThreadId.Value.ToString()), "message_thread_id");

            foreach (var (name, value) in fields)
                form.Add(new StringContent(value), name);

            return await _httpClient.PostAsync(url, form, innerCt);
        }, ct, rejectionLevel: LogLevel.Debug);
    }

    private Task SendTextAsync(TelegramMessage msg, CancellationToken ct)
    {
        var url = $"https://api.telegram.org/bot{_options.BotToken}/sendMessage";
        var useMarkdown = !msg.IsPlainText;

        return SendWithRetryAsync("sendMessage", async innerCt =>
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(_options.ChatId), "chat_id");
            form.Add(new StringContent(msg.Text ?? ""), "text");

            if (useMarkdown)
                form.Add(new StringContent("Markdown"), "parse_mode");

            if (_options.MessageThreadId.HasValue)
                form.Add(new StringContent(_options.MessageThreadId.Value.ToString()), "message_thread_id");

            return await _httpClient.PostAsync(url, form, innerCt);
        }, ct, body =>
        {
            // An unpaired "_", "*", "`" or "[": send the text as it is instead of losing it
            if (!useMarkdown || !body.Contains("can't parse entities", StringComparison.OrdinalIgnoreCase))
                return false;

            useMarkdown = false;
            return true;
        });
    }

    private Task SendFileAsync(TelegramMessage msg, CancellationToken ct)
    {
        var url = $"https://api.telegram.org/bot{_options.BotToken}/sendDocument";
        var bytes = System.Text.Encoding.UTF8.GetBytes(msg.FileContent ?? "");
        var filename = $"log-{DateTime.UtcNow:yyyyMMdd-HHmmss}.txt";

        return SendWithRetryAsync("sendDocument", async innerCt =>
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(_options.ChatId), "chat_id");

            if (_options.MessageThreadId.HasValue)
                form.Add(new StringContent(_options.MessageThreadId.Value.ToString()), "message_thread_id");

            // No parse_mode: the caption contains type names and paths, not Markdown
            form.Add(new StringContent(msg.Caption ?? "Log"), "caption");

            if (msg.SilentReplyTo is { } replyTo)
            {
                form.Add(new StringContent(JsonSerializer.Serialize(new { message_id = replyTo })), "reply_parameters");
                form.Add(new StringContent("true"), "disable_notification");
            }

            var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("text/plain");
            form.Add(file, "document", filename);

            return await _httpClient.PostAsync(url, form, innerCt);
        }, ct);
    }

    private readonly record struct ApiResult(int StatusCode, string Body)
    {
        public bool IsSuccess => StatusCode is >= 200 and < 300;

        /// <summary>Telegram understood the request and refused it: the same request would fail again.</summary>
        public bool IsRejected => StatusCode is >= 400 and < 500 and not 429;

        public long? MessageId
        {
            get
            {
                try
                {
                    using var json = JsonDocument.Parse(Body);
                    return json.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
                {
                    return null;
                }
            }
        }
    }

    private async Task<ApiResult> SendWithRetryAsync(
        string operation,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken ct,
        Func<string, bool>? tryFixBadRequest = null,
        LogLevel rejectionLevel = LogLevel.Error)
    {
        var maxAttempts = _options.MaxRetryCount + 1;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                using var response = await send(ct);

                if (response.IsSuccessStatusCode)
                    return new ApiResult((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));

                var statusCode = (int)response.StatusCode;
                var isRetryable = statusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests;

                if (!isRetryable || attempt == maxAttempts)
                {
                    var body = await response.Content.ReadAsStringAsync(ct);

                    if (response.StatusCode == HttpStatusCode.BadRequest && tryFixBadRequest?.Invoke(body) == true)
                    {
                        attempt--; // a corrected request is not a retry
                        continue;
                    }

                    _logger.Log(isRetryable ? LogLevel.Error : rejectionLevel,
                        "{Operation} failed with {StatusCode}: {Body}", operation, statusCode, body);
                    return new ApiResult(statusCode, body);
                }

                var delay = GetRetryDelay(response, attempt);
                _logger.LogWarning("{Operation} returned {StatusCode}, retrying in {Delay}s ({Attempt}/{Max})",
                    operation, statusCode, delay.TotalSeconds, attempt, maxAttempts);

                await Task.Delay(delay, ct);
            }
            catch (HttpRequestException ex) when (attempt < maxAttempts)
            {
                var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt - 1));
                _logger.LogWarning(ex, "{Operation} request failed, retrying in {Delay}s ({Attempt}/{Max})",
                    operation, delay.TotalSeconds, attempt, maxAttempts);
                await Task.Delay(delay, ct);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "{Operation} failed after {Max} attempt(s)", operation, maxAttempts);
            }
        }

        return new ApiResult(0, "");
    }

    private static TimeSpan GetRetryDelay(HttpResponseMessage response, int attempt)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests
            && response.Headers.RetryAfter?.Delta is { } delta)
            return delta;

        return TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)); // 1s, 2s, 4s, 8s...
    }
}
