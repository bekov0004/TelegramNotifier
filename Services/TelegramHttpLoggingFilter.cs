using Microsoft.Extensions.Http;

namespace TelegramNotifier.Services;

/// <summary>
/// Telegram requires the bot token in the URL, and IHttpClientFactory logs every URL.
/// Removes those logging handlers from this library's client only; the worker logs failures itself.
/// </summary>
internal sealed class TelegramHttpLoggingFilter : IHttpMessageHandlerBuilderFilter
{
    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) => builder =>
    {
        next(builder);

        if (builder.Name != nameof(TelegramBackgroundWorker))
            return;

        for (var i = builder.AdditionalHandlers.Count - 1; i >= 0; i--)
        {
            if (builder.AdditionalHandlers[i].GetType().Namespace == "Microsoft.Extensions.Http.Logging")
                builder.AdditionalHandlers.RemoveAt(i);
        }
    };
}
