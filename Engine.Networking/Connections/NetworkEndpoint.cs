public readonly record struct NetworkEndpoint
{
    public NetworkEndpoint(string host, int port)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);

        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        Host = host;
        Port = port;
        Uri = null;
    }

    public NetworkEndpoint(System.Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        if (!uri.IsAbsoluteUri ||
            string.IsNullOrWhiteSpace(uri.Host))
            throw new ArgumentException(
                "An absolute network URI is required.",
                nameof(uri));

        if (uri.Scheme is not ("ws" or "wss" or "https"))
            throw new ArgumentException(
                "Supported URI schemes are ws, wss and https.",
                nameof(uri));

        Uri = uri;
        Host = uri.Host;
        Port = uri.Port;
    }

        Host = uri.Host;
        Port = uri.Port;
        Uri = uri;
    }

    public string Host { get; }
    public int Port { get; }
    public System.Uri? Uri { get; }

    public bool IsUri => Uri is not null;
}