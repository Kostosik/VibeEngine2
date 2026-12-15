using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Engine.Graphics.Resources;
using Engine.Graphics.WebGL.Interop;

namespace Engine.Graphics.WebGL.Resources;

[SupportedOSPlatform("browser")]
public sealed class WebGLGraphicsBufferManager :
    IGraphicsBufferManager,
    IDisposable
{
    private sealed class Entry
    {
        public required JSObject NativeBuffer { get; init; }

        public required GraphicsBufferDescription Description { get; init; }
    }

    private readonly WebGLContextApi _api;

    private readonly Dictionary<
        GraphicsBufferHandle,
        Entry> _buffers = new();

    private uint _nextHandle = 1;

    private bool _disposed;

    public WebGLGraphicsBufferManager(
        WebGLGraphicsDeviceContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _api = context.Api;
    }

    public GraphicsBufferHandle Create(
        GraphicsBufferDescription description)
    {
        ThrowIfDisposed();

        ValidateDescription(description);

        var nativeBuffer = _api.CreateBuffer(
            description.SizeInBytes,
            ToWebGLUsage(description.Usage));

        try
        {
            var handle = CreateHandle();

            _buffers.Add(
                handle,
                new Entry
                {
                    NativeBuffer = nativeBuffer,
                    Description = description
                });

            return handle;
        }
        catch
        {
            DeleteNativeBuffer(nativeBuffer);
            throw;
        }
    }

    public void Update(
        GraphicsBufferHandle buffer,
        ReadOnlySpan<byte> data,
        int offsetInBytes = 0)
    {
        ThrowIfDisposed();

        var entry = GetEntry(buffer);

        if (offsetInBytes < 0 ||
            offsetInBytes > entry.Description.SizeInBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(offsetInBytes));
        }

        if (data.Length >
            entry.Description.SizeInBytes - offsetInBytes)
        {
            throw new ArgumentException(
                "The data does not fit inside the graphics buffer.",
                nameof(data));
        }

        if (data.IsEmpty)
        {
            return;
        }

        _api.UpdateBuffer(
            entry.NativeBuffer,
            offsetInBytes,
            data.ToArray());
    }

    public bool Exists(
        GraphicsBufferHandle buffer)
    {
        ThrowIfDisposed();

        return buffer.IsValid &&
               _buffers.ContainsKey(buffer);
    }

    public GraphicsBufferDescription GetDescription(
        GraphicsBufferHandle buffer)
    {
        ThrowIfDisposed();

        return GetEntry(buffer).Description;
    }

    public void Destroy(
        GraphicsBufferHandle buffer)
    {
        ThrowIfDisposed();

        if (!_buffers.TryGetValue(
                buffer,
                out var entry))
        {
            return;
        }

        DeleteNativeBuffer(entry.NativeBuffer);

        _buffers.Remove(buffer);
    }

    internal JSObject GetNativeBuffer(
        GraphicsBufferHandle buffer)
    {
        ThrowIfDisposed();

        return GetEntry(buffer).NativeBuffer;
    }

    private void DeleteNativeBuffer(JSObject nativeBuffer)
    {
        try
        {
            _api.DeleteBuffer(nativeBuffer);
        }
        finally
        {
            nativeBuffer.Dispose();
        }
    }

    private static void ValidateDescription(
        GraphicsBufferDescription description)
    {
        if (description.SizeInBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(description),
                "Graphics buffer size must be greater than zero.");
        }

        if (!Enum.IsDefined(description.Type))
        {
            throw new ArgumentOutOfRangeException(
                nameof(description.Type));
        }

        if (!Enum.IsDefined(description.Usage))
        {
            throw new ArgumentOutOfRangeException(
                nameof(description.Usage));
        }
    }

    private static int ToWebGLUsage(
        GraphicsBufferUsage usage)
    {
        return usage switch
        {
            GraphicsBufferUsage.Static => 0x88E4,
            GraphicsBufferUsage.Dynamic => 0x88E8,
            GraphicsBufferUsage.Stream => 0x88E0,

            _ => throw new ArgumentOutOfRangeException(
                nameof(usage))
        };
    }

    private GraphicsBufferHandle CreateHandle()
    {
        if (_nextHandle == 0)
        {
            throw new InvalidOperationException(
                "Graphics buffer handle space is exhausted.");
        }

        var value = _nextHandle;

        _nextHandle = value == uint.MaxValue
            ? 0
            : value + 1;

        return new GraphicsBufferHandle(value);
    }

    private Entry GetEntry(
        GraphicsBufferHandle buffer)
    {
        if (!buffer.IsValid ||
            !_buffers.TryGetValue(
                buffer,
                out var entry))
        {
            throw new KeyNotFoundException(
                $"Graphics buffer '{buffer.Value}' was not found.");
        }

        return entry;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        var errors = new List<Exception>();

        foreach (var entry in _buffers.Values)
        {
            try
            {
                DeleteNativeBuffer(entry.NativeBuffer);
            }
            catch (Exception exception)
            {
                errors.Add(exception);
            }
        }

        _buffers.Clear();
        _disposed = true;

        if (errors.Count > 0)
        {
            throw new AggregateException(
                "One or more WebGL graphics buffers could not be released.",
                errors);
        }
    }
}