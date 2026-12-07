using System.Net;
using March7thHoney.Util;
using March7thHoney.WebServer.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace March7thHoney.WebServer;

public class WebProgram
{
    public static WebApplication? CurrentApp { get; private set; }

    public static void Main(string[] args, int port, string address)
    {
        var app = BuildWebApp(args, port, address);
        CurrentApp = app;
        app.Start();
    }

    public static async Task StartAsync(string[] args, int port, string address,
        CancellationToken cancellationToken = default)
    {
        var app = BuildWebApp(args, port, address);
        CurrentApp = app;
        await app.StartAsync(cancellationToken);
    }

    public static async Task StopAsync()
    {
        var app = CurrentApp;
        CurrentApp = null;
        if (app == null) return;
        try { await app.StopAsync(); }
        catch { /* best effort shutdown */ }
        await app.DisposeAsync();
    }

    public static WebApplication BuildWebApp(string[] args, int port, string address)
    {
        if (OperatingSystem.IsAndroid())
        {
            // Avoid FileSystemWatcher/inotify watchers inside Android's sandboxed filesystem.
            Environment.SetEnvironmentVariable("DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE", "false");
        }

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = Directory.GetCurrentDirectory()
        });

        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(address);

        if (ConfigManager.Config.HttpServer.UseSSL)
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.Listen(IPAddress.Any, port, listenOptions =>
                {
                    listenOptions.UseHttps(
                        ConfigManager.Config.KeyStore.KeyStorePath,
                        ConfigManager.Config.KeyStore.KeyStorePassword
                    );
                });
            });

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var proxy in ConfigManager.Config.HttpServer.TrustedProxies ?? [])
            {
                if (!IPAddress.TryParse(proxy, out var ip))
                    throw new InvalidOperationException($"Invalid HttpServer.TrustedProxies address: {proxy}");
                options.KnownProxies.Add(ip);
            }
            // The middleware interprets two empty trust lists as trusting everyone.
            if (options.KnownProxies.Count == 0) options.ForwardedHeaders = ForwardedHeaders.None;
            options.ForwardLimit = 1;
        });

        builder.Services.AddCors(options =>
        {
            options.AddPolicy("AllowAll",
                policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
        });

        // Use source-generated JSON metadata (AOT/trim safe) for all endpoint
        // serialization and body binding, ahead of the reflection-based resolver.
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, WebJsonContext.Default));

        var app = builder.Build();

        app.UseForwardedHeaders();

        // Buffer the response so we can emit an explicit Content-Length and strip
        // Transfer-Encoding: chunked — some game clients are strict about this.
        app.Use(async (context, next) =>
        {
            using var buffer = new MemoryStream();
            var response = context.Response;

            var bodyStream = response.Body;
            response.Body = buffer;

            try
            {
                await next.Invoke();
                buffer.Position = 0;

                if (!response.HasStarted)
                {
                    context.Response.Headers["Content-Length"] = (response.ContentLength ?? buffer.Length).ToString();
                    context.Response.Headers.Remove("Transfer-Encoding");
                }

                await buffer.CopyToAsync(bodyStream);
            }
            finally
            {
                response.Body = bodyStream;
            }
        });

        if (ConfigManager.Config.HttpServer.UseSSL)
            app.UseHttpsRedirection();

        app.UseCors("AllowAll");

        // Minimal API endpoints (converted from MVC controllers).
        app.MapLogServerRoutes();
        app.MapGateServerRoutes();
        app.MapServerExchangeRoutes();
        app.MapWebAccountRoutes();
        app.MapMuipServerRoutes();
        app.MapHandbookRoutes();
        app.MapJsonRoutes();
        app.MapConsoleRoutes();
        app.MapDispatchRoutes();
        app.MapSdkShopRoutes();
        app.MapAdminRoutes();

        return app;
    }
}
