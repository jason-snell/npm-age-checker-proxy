using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace npm_proxy;

internal class Program {
    private static readonly HttpClient httpClient = new HttpClient(new SocketsHttpHandler {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 100
    });

    private static ProxyConfig config = new ProxyConfig();

    static async Task Main(string[] args) {
        config.MinAgeDays = int.Parse(Environment.GetEnvironmentVariable("MIN_AGE_DAYS") ?? "30");
        config.UpstreamRegistry = "https://registry.npmjs.org".TrimEnd('/');
        config.Port = 3251;

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://*:{config.Port}/");
        listener.IgnoreWriteExceptions = true;

        try {
            listener.Start();
        }
        catch (Exception ex) {
            Console.WriteLine($"[CRITICAL] Failed to start listener: {ex.Message}");
            return;
        }

        Console.WriteLine($"[READY] Proxy listening on port {config.Port}");
        Console.WriteLine($"[CONFIG] Upstream: {config.UpstreamRegistry}");
        Console.WriteLine($"[CONFIG] Min Age: {config.MinAgeDays} days");

        while (listener.IsListening) {
            try {
                var context = await listener.GetContextAsync();
                _ = HandleRequest(context);
            }
            catch (HttpListenerException) {
                if (!listener.IsListening) {
                    break;
                }
            }
            catch (Exception ex) {
                Console.WriteLine($"[ERROR] Listener loop: {ex.Message}");
            }
        }
    }

    private static async Task HandleRequest(HttpListenerContext context) {
        try {
            var path = context.Request.Url?.AbsolutePath ?? "/";
            var pkg = PackageParser.Extract(path);

            if (pkg != null) {
                var result = await AgeChecker.Check(httpClient, config.UpstreamRegistry, pkg.Name, pkg.Version, config.MinAgeDays);

                if (!result.Allowed) {
                    Console.WriteLine($"[BLOCKED] {result.Reason}");
                    await SendJsonResponse(context, 403, new { error = result.Reason });
                    return;
                }

                Console.WriteLine($"[ALLOWED] {pkg.Name}@{pkg.Version ?? "latest"} ({result.AgeDays:F0} days old)");
            }

            await ProxyRequest(context, path);
        }
        catch (Exception ex) {
            Console.WriteLine($"[ERROR] Request handling: {ex.Message}");
            context.Response.StatusCode = 500;
        }
        finally {
            context.Response.Close();
        }
    }

    private static async Task ProxyRequest(HttpListenerContext context, string path) {
        var upstreamUrl = config.UpstreamRegistry + path + context.Request.Url?.Query;

        using var requestMessage = new HttpRequestMessage(HttpMethod.Get, upstreamUrl);
        requestMessage.Headers.Add("User-Agent", "jason-snell/npm-age-checker/2.0");

        using var upstreamResponse = await httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead);

        context.Response.StatusCode = (int)upstreamResponse.StatusCode;

        foreach (var header in upstreamResponse.Headers) {
            if (header.Key.StartsWith("x-", StringComparison.OrdinalIgnoreCase) ||
                header.Key.Equals("etag", StringComparison.OrdinalIgnoreCase) ||
                header.Key.Equals("last-modified", StringComparison.OrdinalIgnoreCase)) {
                context.Response.Headers.Add(header.Key, string.Join(", ", header.Value));
            }
        }

        if (upstreamResponse.Content.Headers.ContentType != null) {
            context.Response.ContentType = upstreamResponse.Content.Headers.ContentType.ToString();
        }

        if (upstreamResponse.Content.Headers.ContentLength.HasValue) {
            context.Response.ContentLength64 = upstreamResponse.Content.Headers.ContentLength.Value;
        }

        using var responseStream = await upstreamResponse.Content.ReadAsStreamAsync();
        await responseStream.CopyToAsync(context.Response.OutputStream);
    }

    private static async Task SendJsonResponse(HttpListenerContext context, int statusCode, object body) {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(body);
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
    }
}

public class ProxyConfig {
    public int MinAgeDays { get; set; } = 30;
    public string UpstreamRegistry { get; set; } = "https://registry.npmjs.org";
    public int Port { get; set; } = 3251;
}