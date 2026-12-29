using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;

namespace YukkuriMovieMaker4Marathon;

public sealed class GpxMiniMapShapePlugin : IShapePlugin
{
    public string Name => "GPXミニマップ";

    public bool IsExoShapeSupported => false;

    public bool IsExoMaskSupported => false;

    public IShapeParameter CreateShapeParameter(SharedDataStore? sharedData)
        => new GpxMiniMapShapeParameter(sharedData);
}