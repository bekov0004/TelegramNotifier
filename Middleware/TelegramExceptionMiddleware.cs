using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TelegramNotifier.Services;

namespace TelegramNotifier.Middleware;

internal sealed class TelegramExceptionMiddleware
{
    private readonly RequestDelegate _next;

    public TelegramExceptionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task Invoke(HttpContext context, ITelegramNotifier notifier)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            try
            {
                await notifier.SendExceptionAsync(ex, context);
            }
            catch (Exception notifierError)
            {
                // The application must see its own exception, not ours
                context.RequestServices?.GetService<ILogger<TelegramExceptionMiddleware>>()
                    ?.LogError(notifierError, "Failed to queue the exception for Telegram");
            }

            throw;
        }
    }
}
