namespace Engine.Hosting.Server.WebSockets;

public sealed class WebSocketTransportHostingOptions
{
    /// <summary>
    /// Exact Origin values accepted by the WebSocket middleware.
    /// An empty list leaves origin filtering to the application/deployment.
    /// Origin filtering is not client authentication.
    /// </summary>
    public IList<string> AllowedOrigins { get; } = new List<string>();

    public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(30);

    internal void Validate()
    {
        if (KeepAliveInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(KeepAliveInterval));
        }

        if (AllowedOrigins.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException(
                "Allowed origins must not contain null or whitespace values.",
                nameof(AllowedOrigins));
        }
    }
}
