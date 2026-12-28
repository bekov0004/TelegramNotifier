using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using TelegramNotifier.Delivery;
using TelegramNotifier.LiveCards;
using TelegramNotifier.Models;
using TelegramNotifier.Reports;
using TelegramNotifier.Services;
using TelegramNotifier.Telegram;

namespace TelegramNotifier.Extensions;

public static class ServiceCollectionExtensions
{
    // From code only
    public static IServiceCollection AddTelegramNotifier(
        this IServiceCollection services,
        Action<TelegramNotifierOptions> configure)
    {
        services.Configure<TelegramNotifierOptions>(configure);
        return services.RegisterServices();
    }

    // From an appsettings section only
    public static IServiceCollection AddTelegramNotifier(
        this IServiceCollection services,
        IConfigurationSection section)
    {
        services.Configure<TelegramNotifierOptions>(section);
        return services.RegisterServices();
    }

    // An appsettings section, overridden from code
    public static IServiceCollection AddTelegramNotifier(
        this IServiceCollection services,
        IConfigurationSection section,
        Action<TelegramNotifierOptions> configure)
    {
        services.Configure<TelegramNotifierOptions>(section);
        services.PostConfigure<TelegramNotifierOptions>(configure);
        return services.RegisterServices();
    }

    private static IServiceCollection RegisterServices(this IServiceCollection services)
    {
        services.AddOptions<TelegramNotifierOptions>()
            .PostConfigure<IHostEnvironment>((options, env) =>
            {
                options.ApplicationName ??= env.ApplicationName;
                options.EnvironmentName ??= env.EnvironmentName;
            });

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TelegramNotifierOptions>, TelegramNotifierOptionsValidator>());

        services.AddSingleton<ITelegramNotifier, Notifier>();

        // What to say about an exception, and whether to say it again
        services.AddSingleton<ExceptionReport>();
        services.AddSingleton<DuplicateThrottle>();

        // Sending in the background
        services.AddSingleton<DeliveryQueue>();
        services.AddHostedService<DeliveryWorker>();

        // Live cards
        services.AddSingleton<LiveCardRegistry>();
        services.AddSingleton<LiveCardReporter>();
        services.AddHostedService<LiveCardUpdater>();

        // Telegram
        services.AddSingleton<TelegramClient>();
        services.AddHttpClient(TelegramNotifierOptions.HttpClientName);
        // First, so that it runs after the filter that adds the logging handlers
        services.Insert(0, ServiceDescriptor.Singleton<IHttpMessageHandlerBuilderFilter, TelegramHttpLoggingFilter>());

        return services;
    }
}
