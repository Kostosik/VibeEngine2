
namespace Engine.Hosting.Browser;

public sealed class BrowserInputOptions
{
    public string ModuleUrl { get; init; } =
        "/_content/Engine.Hosting.Browser/browser-input.js";

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ModuleUrl);
    }
}
