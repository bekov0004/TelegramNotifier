using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramNotifier.Models;

namespace TelegramNotifier.Telegram;

/// <summary>
/// The only place that talks to the Bot API: builds the request, repeats it after a temporary failure
/// and logs what went wrong. It does not know what the messages mean.
/// </summary>
internal sealed class TelegramClient
{
    private readonly TelegramNotifierOptions _options;
    private readonly HttpClient _httpClient;
    private readonly ILogger<TelegramClient> _logger;

    public TelegramClient(IOptions<TelegramNotifierOptions> options, IHttpClientFactory httpClientFactory, ILogger<TelegramClient> logger)
    {
        _options = options.Value;
        _httpClient = httpClientFactory.CreateClient(TelegramNotifierOptions.HttpClientName);
        _logger = logger;
    }

    public async Task<TelegramResult> SendAsync(TelegramRequest request, CancellationToken ct)
    {
        var maxAttempts = _options.MaxRetryCount + 1;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var delay = TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)); // 1s, 2s, 4s, 8s...
            try
            {
                using var content = BuildContent(request);
                using var response = await _httpClient.PostAsync($"https://api.telegram.org/bot{_options.BotToken}/{request.Method}", content, ct);

                var result = new TelegramResult((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
                if (result.IsSuccess)
                    return result;

                if (!result.IsTemporaryFailure || attempt == maxAttempts)
                {
                    LogFailure(request, result);
                    return result;
                }

                if (result.StatusCode == 429 && response.Headers.RetryAfter?.Delta is { } requested)
                    delay = requested;

                _logger.LogWarning("{Operation} returned {StatusCode}, retrying in {Delay}s ({Attempt}/{Max})",
                    request.Method, result.StatusCode, delay.TotalSeconds, attempt, maxAttempts);
            }
            catch (Exception ex) when (IsNetworkFailure(ex, ct) && attempt < maxAttempts)
            {
                _logger.LogWarning(ex, "{Operation} request failed, retrying in {Delay}s ({Attempt}/{Max})",
                    request.Method, delay.TotalSeconds, attempt, maxAttempts);
            }
            catch (Exception ex) when (IsNetworkFailure(ex, ct))
            {
                _logger.LogError(ex, "{Operation} failed after {Max} attempt(s)", request.Method, maxAttempts);
                break;
            }

            await Task.Delay(delay, ct);
        }

        return TelegramResult.NoAnswer;
    }

    // HttpClient reports its own timeout as a cancellation
    private static bool IsNetworkFailure(Exception ex, CancellationToken ct)
        => ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested);

    private void LogFailure(TelegramRequest request, TelegramResult result)
    {
        var level = result.IsRejected && request.IsExpectedRefusal(result) ? LogLevel.Debug : LogLevel.Error;
        _logger.Log(level, "{Operation} failed with {StatusCode}: {Body}", request.Method, result.StatusCode, result.Body);
    }

    // Built for every attempt: HttpClient disposes the content it has sent
    private MultipartFormDataContent BuildContent(TelegramRequest request)
    {
        var form = new MultipartFormDataContent { { new StringContent(_options.ChatId), "chat_id" } };

        if (request.IsNewMessage && _options.MessageThreadId is { } topic)
            form.Add(new StringContent(topic.ToString()), "message_thread_id");

        foreach (var (name, value) in request.Fields)
            form.Add(new StringContent(value), name);

        if (request.File is { } file)
        {
            var document = new ByteArrayContent(Encoding.UTF8.GetBytes(file.Content));
            document.Headers.ContentType = MediaTypeHeaderValue.Parse("text/plain");
            form.Add(document, "document", file.Name);
        }

        return form;
    }
}
