using Engine.Networking.Connections;
using Engine.Networking.Transport;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Engine.Hosting.Server.WebSockets;

public static class WebSocketTransportApplicationBuilderExtensions
{
    public static IApplicationBuilder UseWebSocketTransport(
        this IApplicationBuilder app,
        string path,
        WebSocketTransport transport,
        Action<WebSocketTransportHostingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(transport);

        if (!path.StartsWith("/", StringComparison.Ordinal) ||
            path.StartsWith("//", StringComparison.Ordinal) ||
            path.Contains('?') ||
            path.Contains('#'))
        {
            throw new ArgumentException(
                "The WebSocket route must be an absolute application path without a query or fragment.",
                nameof(path));
        }

        var hostingOptions = new WebSocketTransportHostingOptions();
        configure?.Invoke(hostingOptions);
        hostingOptions.Validate();

        var webSocketOptions = new WebSocketOptions
        {
            KeepAliveInterval = hostingOptions.KeepAliveInterval
        };

        foreach (var origin in hostingOptions.AllowedOrigins)
        {
            webSocketOptions.AllowedOrigins.Add(origin);
        }

        app.UseWebSockets(webSocketOptions);

        app.Map(
            path,
            branch => branch.Run(async context =>
            {
                if (!context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode =
                        StatusCodes.Status400BadRequest;

                    return;
                }

                var remoteAddress =
                    context.Connection.RemoteIpAddress;

                var remotePort =
                    context.Connection.RemotePort;

                if (remoteAddress is null ||
                    remotePort is < 1 or > 65535)
                {
                    context.Response.StatusCode =
                        StatusCodes.Status400BadRequest;

                    return;
                }

                var remoteEndpoint = new NetworkEndpoint(
                    remoteAddress.ToString(),
                    remotePort);

                var socket = await context.WebSockets
                    .AcceptWebSocketAsync()
                    .ConfigureAwait(false);

                try
                {
                    // The HTTP request must remain active for the full
                    // lifetime of the accepted WebSocket.
                    await transport.AcceptAsync(
                        socket,
                        remoteEndpoint,
                        context.RequestAborted).ConfigureAwait(false);
                }
                catch
                {
                    socket.Abort();
                    socket.Dispose();
                    throw;
                }
            }));

        return app;
    }
}
