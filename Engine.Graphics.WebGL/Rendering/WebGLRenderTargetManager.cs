using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;
using Engine.Graphics.WebGL.Resources;

namespace Engine.Graphics.WebGL.Rendering;

[SupportedOSPlatform("browser")]
internal sealed class WebGLRenderTargetManager :
    IRenderTargetManager,
    IDisposable
{
    private sealed class Entry
    {
        public required JSObject NativeTarget { get; init; }

        public required TextureHandle ColorTexture { get; init; }

        public required TextureHandle DepthTexture { get; init; }

        public required RenderTargetDescription Description { get; init; }
    }

    private readonly WebGLContextApi _api;

    private readonly WebGLTextureManager _textures;

    private readonly Dictionary<RenderTargetHandle, Entry> _targets = new();

    private uint _nextHandle = 1;

    private bool _disposed;

    public WebGLRenderTargetManager(
        WebGLGraphicsDeviceContext context,
        WebGLTextureManager textures)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(textures);

        _api = context.Api;
        _textures = textures;
    }

    public RenderTargetHandle Create(
        RenderTargetDescription description)
    {
        ThrowIfDisposed();

        description.Validate();

        var entry = CreateEntry(description);

        try
        {
            var handle = CreateHandle();

            _targets.Add(handle, entry);

            return handle;
        }
        catch (Exception exception)
        {
            var errors = new List<Exception>
            {
                exception
            };

            errors.AddRange(DestroyEntry(entry));

            if (errors.Count > 1)
            {
                throw new AggregateException(
                    "Render target creation failed and its resources " +
                    "could not all be released.",
                    errors);
            }

            throw;
        }
    }

    private Entry CreateEntry(
        RenderTargetDescription description)
    {
        TextureHandle colorTexture = TextureHandle.Invalid;
        TextureHandle depthTexture = TextureHandle.Invalid;

        JSObject? nativeTarget = null;

        try
        {
            if (description.HasColorAttachment)
            {
                colorTexture = _textures.Create(
                    new TextureDescription(
                        description.Width,
                        description.Height,
                        description.Format)
                    {
                        ColorSpace = description.ColorSpace
                    });
            }

            if (description.HasDepthAttachment &&
                description.DepthAttachmentMode ==
                    RenderTargetDepthAttachmentMode.Texture)
            {
                depthTexture = _textures.Create(
                    new TextureDescription(
                        description.Width,
                        description.Height,
                        TextureFormat.Depth32Float));
            }

            nativeTarget = _api.CreateRenderTarget(
                colorTexture.IsValid
                    ? _textures.GetNativeTexture(colorTexture)
                    : null,

                depthTexture.IsValid
                    ? _textures.GetNativeTexture(depthTexture)
                    : null,

                description.Width,
                description.Height,
                description.HasColorAttachment,
                description.HasDepthAttachment,
                (int)description.DepthAttachmentMode);

            var entry = new Entry
            {
                NativeTarget = nativeTarget,
                ColorTexture = colorTexture,
                DepthTexture = depthTexture,
                Description = description
            };

            // Передаём владение ресурсами Entry.
            nativeTarget = null;

            return entry;
        }
        catch (Exception exception)
        {
            var errors = new List<Exception>
            {
                exception
            };

            if (nativeTarget is not null)
            {
                TryCleanup(
                    () => _api.DeleteRenderTarget(nativeTarget),
                    errors);

                TryCleanup(
                    nativeTarget.Dispose,
                    errors);
            }

            DestroyTextureIfValid(depthTexture, errors);
            DestroyTextureIfValid(colorTexture, errors);

            if (errors.Count > 1)
            {
                throw new AggregateException(
                    "Render target creation failed and cleanup " +
                    "encountered additional errors.",
                    errors);
            }

            throw;
        }
    }

    public bool Exists(RenderTargetHandle target)
    {
        ThrowIfDisposed();

        return target.IsValid &&
               _targets.ContainsKey(target);
    }

    public RenderTargetDescription GetDescription(
        RenderTargetHandle target)
    {
        ThrowIfDisposed();

        return GetEntry(target).Description;
    }

    public TextureHandle GetColorTexture(
        RenderTargetHandle target)
    {
        ThrowIfDisposed();

        var texture = GetEntry(target).ColorTexture;

        if (!texture.IsValid)
        {
            throw new InvalidOperationException(
                $"Render target '{target.Value}' does not have " +
                "a color attachment.");
        }

        return texture;
    }

    public TextureHandle GetDepthTexture(
        RenderTargetHandle target)
    {
        ThrowIfDisposed();

        var texture = GetEntry(target).DepthTexture;

        if (!texture.IsValid)
        {
            throw new InvalidOperationException(
                $"Render target '{target.Value}' does not have " +
                "a sampleable depth texture.");
        }

        return texture;
    }

    public void Resize(
        RenderTargetHandle target,
        int width,
        int height)
    {
        ThrowIfDisposed();

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var current = GetEntry(target);

        if (current.Description.Width == width &&
            current.Description.Height == height)
        {
            return;
        }

        var newDescription = current.Description with
        {
            Width = width,
            Height = height
        };

        newDescription.Validate();

        // Создаём новый комплект ресурсов, не затрагивая старый.
        var replacement = CreateEntry(newDescription);

        try
        {
            _targets[target] = replacement;
        }
        catch (Exception exception)
        {
            var errors = new List<Exception>
            {
                exception
            };

            errors.AddRange(DestroyEntry(replacement));

            if (errors.Count > 1)
            {
                throw new AggregateException(
                    "Render target resize failed and replacement " +
                    "resources could not all be released.",
                    errors);
            }

            throw;
        }

        // Новый комплект уже установлен.
        // Теперь освобождаем предыдущие ресурсы.
        var cleanupErrors = DestroyEntry(current);

        ThrowIfCleanupFailed(
            "The previous render target resources could not all be released.",
            cleanupErrors);
    }

    public void Destroy(RenderTargetHandle target)
    {
        ThrowIfDisposed();

        if (!_targets.TryGetValue(target, out var entry))
        {
            return;
        }

        _targets.Remove(target);

        var errors = DestroyEntry(entry);

        ThrowIfCleanupFailed(
            $"Render target '{target.Value}' could not be fully released.",
            errors);
    }

    private List<Exception> DestroyEntry(Entry entry)
    {
        var errors = new List<Exception>();

        // Сначала удаляем framebuffer и принадлежащий ему renderbuffer.
        TryCleanup(
            () => _api.DeleteRenderTarget(entry.NativeTarget),
            errors);

        TryCleanup(
            entry.NativeTarget.Dispose,
            errors);

        // Затем освобождаем текстуры через их собственный менеджер.
        DestroyTextureIfValid(entry.DepthTexture, errors);
        DestroyTextureIfValid(entry.ColorTexture, errors);

        return errors;
    }

    private void DestroyTextureIfValid(
        TextureHandle texture,
        List<Exception> errors)
    {
        if (!texture.IsValid)
        {
            return;
        }

        TryCleanup(
            () => _textures.Destroy(texture),
            errors);
    }

    private static void TryCleanup(
        Action action,
        List<Exception> errors)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            errors.Add(exception);
        }
    }

    private static void ThrowIfCleanupFailed(
        string message,
        List<Exception> errors)
    {
        if (errors.Count > 0)
        {
            throw new AggregateException(message, errors);
        }
    }

    private RenderTargetHandle CreateHandle()
    {
        if (_nextHandle == 0)
        {
            throw new InvalidOperationException(
                "Render target handle space is exhausted.");
        }

        var value = _nextHandle;

        _nextHandle = value == uint.MaxValue
            ? 0
            : value + 1;

        return new RenderTargetHandle(value);
    }

    private Entry GetEntry(RenderTargetHandle target)
    {
        if (!target.IsValid ||
            !_targets.TryGetValue(target, out var entry))
        {
            throw new KeyNotFoundException(
                $"Render target '{target.Value}' does not exist.");
        }

        return entry;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        var errors = new List<Exception>();

        foreach (var entry in _targets.Values)
        {
            errors.AddRange(DestroyEntry(entry));
        }

        _targets.Clear();
        _disposed = true;

        ThrowIfCleanupFailed(
            "One or more WebGL render targets could not be released.",
            errors);
    }

    // Эти методы понадобятся будущему WebGLRenderPassExecutor.
    internal void Bind(RenderTargetHandle target)
    {
        ThrowIfDisposed();

        _api.BindRenderTarget(
            GetEntry(target).NativeTarget);
    }

    internal void BindDefault()
    {
        ThrowIfDisposed();

        _api.BindRenderTarget(null);
    }
}