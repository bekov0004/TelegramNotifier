using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TelegramNotifier.Extensions;
using TelegramNotifier.Models;
using TelegramNotifier.Services;

namespace TelegramNotifier.Tests;

/// <summary>A real host with the real worker; only the network is replaced.</summary>
internal sealed class TestHost : IAsyncDisposable
{
    public const string Token = "123456:SECRET-TOKEN";

    public FakeTelegram Telegram { get; } = new();
    public LogCollector Logs { get; } = new();
    public IServiceProvider Services => _host.Services;
    public ITelegramNotifier Notifier { get; }

    private readonly IHost _host;
    private readonly IServiceScope _scope;

    private TestHost(Action<TelegramNotifierOptions>? configure)
    {
        _host = new HostBuilder()
            .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs))
            .ConfigureServices(services =>
            {
                // Before and after the library: applications do both
                services.AddHttpClient("other").ConfigurePrimaryHttpMessageHandler(() => Telegram);
                services.AddTelegramNotifier(options =>
                {
                    options.BotToken = Token;
                    options.ChatId = "1";
                    configure?.Invoke(options);
                });
                services.AddHttpClient(TelegramNotifierOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Telegram);
            })
            .Build();
        _scope = _host.Services.CreateScope();
        Notifier = _scope.ServiceProvider.GetRequiredService<ITelegramNotifier>();
    }

    public static async Task<TestHost> StartAsync(Action<TelegramNotifierOptions>? configure = null)
    {
        var host = new TestHost(configure);
        await host._host.StartAsync();
        return host;
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _scope.Dispose();
        _host.Dispose();
    }
}

internal sealed record Request(string Method, IReadOnlyDictionary<string, string> Fields)
{
    public string? this[string field] => Fields.TryGetValue(field, out var value) ? value : null;
}

/// <summary>Like Telegram, rejects legacy Markdown with an unpaired character.</summary>
internal sealed class FakeTelegram : HttpMessageHandler
{
    private readonly Channel<Request> _requests = Channel.CreateUnbounded<Request>();

    /// <summary>Answers a request instead of the default; null keeps the default.</summary>
    public Func<Request, HttpResponseMessage?> Respond { get; set; } = _ => null;

    public static HttpResponseMessage Rejects(string description) => new(HttpStatusCode.BadRequest)
    {
        Content = new StringContent($"{{\"ok\":false,\"description\":\"Bad Request: {description}\"}}")
    };

    /// <summary>True when nothing is sent for a while.</summary>
    public async Task<bool> IsQuietAsync(int milliseconds = 300)
    {
        await Task.Delay(milliseconds);
        return !_requests.Reader.TryPeek(out _);
    }

    public async Task<Request> NextAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await _requests.Reader.ReadAsync(timeout.Token);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>();
        if (message.Content is MultipartFormDataContent form)
            foreach (var part in form)
                fields[part.Headers.ContentDisposition!.Name!.Trim('"')] = await part.ReadAsStringAsync(ct);

        var request = new Request(message.RequestUri!.Segments[^1], fields);
        _requests.Writer.TryWrite(request);
        if (Respond(request) is { } response)
            return response;

        var text = request["text"] ?? request["caption"] ?? "";
        var broken = request["parse_mode"] == "Markdown" && "_*`".Any(c => text.Count(x => x == c) % 2 == 1);
        return broken
            ? new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent("{\"ok\":false,\"description\":\"Bad Request: can't parse entities: Can't find end of the entity\"}")
            }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true,\"result\":{\"message_id\":77}}") };
    }

    // The factory disposes handlers; this one is shared
    protected override void Dispose(bool disposing) { }
}

internal sealed class LogCollector : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider? _scopes;

    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string category) => new Logger(this, category);
    public void SetScopeProvider(IExternalScopeProvider scopes) => _scopes = scopes;
    public void Dispose() { }

    private sealed class Logger : ILogger
    {
        private readonly LogCollector _owner;
        private readonly string _category;

        public Logger(LogCollector owner, string category) => (_owner, _category) = (owner, category);

        IDisposable ILogger.BeginScope<TState>(TState state) => _owner._scopes!.Push(state);
        public bool IsEnabled(LogLevel level) => true;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format)
        {
            var line = $"{level} {_category}: {format(state, error)} {error}";
            _owner._scopes?.ForEachScope((scope, _) => line += $" => {scope}", 0);
            _owner.Lines.Enqueue(line);
        }
    }
}
