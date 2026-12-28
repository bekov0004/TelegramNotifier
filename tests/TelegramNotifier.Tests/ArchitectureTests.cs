using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TelegramNotifier.Extensions;
using TelegramNotifier.Models;
using TelegramNotifier.Services;
using Xunit;

namespace TelegramNotifier.Tests;

public class ArchitectureTests
{
    /// <summary>Everything public is a promise to applications. A new type here should be a decision, not an accident.</summary>
    [Fact]
    public void Only_the_api_is_public()
    {
        var expected = new[] { typeof(Extensions.ApplicationBuilderExtensions), typeof(ITelegramNotifier), typeof(ServiceCollectionExtensions), typeof(TelegramNotifierOptions) };

        Assert.Equal(expected.OrderBy(t => t.Name), typeof(ITelegramNotifier).Assembly.GetExportedTypes().OrderBy(t => t.Name));
    }

    [Fact]
    public async Task Notifier_can_be_used_by_singletons()
    {
        await using var host = await TestHost.StartAsync();
        using var scope = host.Services.CreateScope();

        Assert.Same(host.Services.GetRequiredService<ITelegramNotifier>(), scope.ServiceProvider.GetRequiredService<ITelegramNotifier>());
    }

    [Fact]
    public async Task Temporary_failure_is_retried_and_a_refusal_is_not()
    {
        await using var host = await TestHost.StartAsync(o => o.MessageThreadId = 7);
        var answers = new Queue<HttpResponseMessage>(new[]
        {
            new HttpResponseMessage(HttpStatusCode.InternalServerError),
            FakeTelegram.Rejects("chat not found")
        });
        host.Telegram.Respond = _ => answers.TryDequeue(out var answer) ? answer : null;

        await host.Notifier.SendMessageAsync("first");
        await host.Notifier.SendMessageAsync("second");

        Assert.EndsWith("first", (await host.Telegram.NextAsync())["text"]);
        var retry = await host.Telegram.NextAsync();
        Assert.EndsWith("first", retry["text"]);
        Assert.Equal("7", retry["message_thread_id"]);
        Assert.EndsWith("second", (await host.Telegram.NextAsync())["text"]);
        Assert.Contains(host.Logs.Lines, line => line.StartsWith("Error") && line.Contains("chat not found"));
    }

    [Fact]
    public async Task Middleware_reports_and_rethrows_in_a_real_pipeline()
    {
        await using var host = await TestHost.StartAsync();
        var original = new InvalidOperationException("from the endpoint");
        var app = new ApplicationBuilder(host.Services);
        app.UseTelegramNotifier();
        app.Run(_ => throw original);

        var context = new DefaultHttpContext { RequestServices = host.Services, Request = { Method = "GET", Path = "/orders" } };
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => app.Build()(context));

        Assert.Same(original, thrown);
        var text = (await host.Telegram.NextAsync())["text"];
        Assert.Contains("from the endpoint", text);
        Assert.Contains("/orders", text);
    }
}
