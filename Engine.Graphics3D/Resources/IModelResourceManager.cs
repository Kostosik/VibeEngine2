using Engine.Core.Assets;
using Engine.Graphics3D.Models;

namespace Engine.Graphics3D.Resources;

public interface IModelResourceManager : IDisposable
{
    ModelResource Load(AssetPath path);

    bool IsLoaded(AssetPath path);

    bool TryGet(
        AssetPath path,
        out ModelResource? resource);

    bool Unload(AssetPath path);

    void UnloadAll();
}