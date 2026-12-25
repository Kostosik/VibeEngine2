namespace Engine.Core.Application;

/// <summary>
/// Represents an optional user interface runtime
/// managed by the application lifecycle.
/// </summary>
public interface IUiRuntime : IDisposable
{
    void Resize(int width, int height);

    void Update(double deltaSeconds);

    void Render();
}