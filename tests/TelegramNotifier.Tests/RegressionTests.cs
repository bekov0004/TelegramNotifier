using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TelegramNotifier.Middleware;
using TelegramNotifier.Services;
using Xunit;

namespace TelegramNotifier.Tests;

public class RegressionTests
{
    private static HttpContext Context(TestHost host, string path = "/api/user_profile") => new DefaultHttpContext
    {
        RequestServices = host.Services,
        Request = { Method = "GET", Path = path }
    };

    [Fact]
    public async Task Message_with_broken_markdown_is_sent_again_as_plain_text()
    {
        // Without retries too: correcting the request is not a retry
        await using var host = await TestHost.StartAsync(o => o.MaxRetryCount = 0);

        await host.Notifier.SendMessageAsync("user_name logged in");

        var first = await host.Telegram.NextAsync();
        var second = await host.Telegram.NextAsync();
        Assert.Equal("Markdown", first["parse_mode"]);
        Assert.Null(second["parse_mode"]);
        Assert.Contains("user_name logged in", second["text"]);
    }

    [Fact]
    public async Task Message_with_valid_markdown_keeps_its_formatting()
    {
        await using var host = await TestHost.StartAsync();

        await host.Notifier.SendMessageAsync("*done*");
        await host.Notifier.SendMessageAsync("next");

        var first = await host.Telegram.NextAsync();
        Assert.Equal("Markdown", first["parse_mode"]);
        Assert.Contains("*done*", first["text"]);
        Assert.Contains("next", (await host.Telegram.NextAsync())["text"]);
    }

    [Fact]
    public async Task Short_exception_report_is_plain_text()
    {
        await using var host = await TestHost.StartAsync();

        await host.Notifier.SendExceptionAsync(new Exception("bad_value"), Context(host));

        var request = await host.Telegram.NextAsync();
        Assert.Equal("sendMessage", request.Method);
        Assert.Null(request["parse_mode"]);
        Assert.Contains("bad_value", request["text"]);
    }

    [Fact]
    public async Task File_caption_is_plain_text()
    {
        await using var host = await TestHost.StartAsync();

        await host.Notifier.SendExceptionAsync(new Exception(new string('x', 3000)), Context(host));

        var request = await host.Telegram.NextAsync();
        Assert.Equal("sendDocument", request.Method);
        Assert.Null(request["parse_mode"]);
        Assert.Contains("/api/user_profile", request["caption"]);
    }

    [Fact]
    public async Task Bot_token_is_not_logged()
    {
        await using var host = await TestHost.StartAsync();

        await host.Notifier.SendMessageAsync("one");
        await host.Notifier.SendMessageAsync("two");
        await host.Telegram.NextAsync();
        await host.Telegram.NextAsync(); // the first request has been logged completely by now

        Assert.DoesNotContain(host.Logs.Lines, line => line.Contains("SECRET-TOKEN"));
    }

    [Fact]
    public async Task Other_http_clients_are_still_logged()
    {
        await using var host = await TestHost.StartAsync();

        await host.Services.GetRequiredService<IHttpClientFactory>().CreateClient("other").GetAsync("https://example.com/page");

        Assert.Contains(host.Logs.Lines, line => line.Contains("https://example.com/page"));
    }

    [Fact]
    public async Task Broken_formatter_does_not_hide_the_exception()
    {
        await using var host = await TestHost.StartAsync(o => o.ExceptionFormatter = (_, _) => throw new FormatException("formatter bug"));
        var original = new InvalidOperationException("original");
        var middleware = new TelegramExceptionMiddleware(_ => throw original);

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => middleware.Invoke(Context(host), host.Notifier));

        Assert.Same(original, thrown);
        var text = (await host.Telegram.NextAsync())["text"];
        Assert.Contains("InvalidOperationException: original", text);
        Assert.Contains("FormatException: formatter bug", text);
    }

    [Fact]
    public async Task Failing_notifier_does_not_hide_the_exception()
    {
        await using var host = await TestHost.StartAsync();
        var original = new InvalidOperationException("original");
        var middleware = new TelegramExceptionMiddleware(_ => throw original);

        var thrown = await Assert.ThrowsAnyAsync<Exception>(() => middleware.Invoke(Context(host), new FailingNotifier()));

        Assert.Same(original, thrown);
        Assert.Contains(host.Logs.Lines, line => line.Contains("notifier bug"));
    }

    private sealed class FailingNotifier : ITelegramNotifier
    {
        public Task SendExceptionAsync(Exception ex, HttpContext? context = null) => throw new Exception("notifier bug");
        public Task SendMessageAsync(string message, Microsoft.Extensions.Logging.LogLevel level) => Task.CompletedTask;
    }
}
