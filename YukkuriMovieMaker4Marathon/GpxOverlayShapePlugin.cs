using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;

namespace YukkuriMovieMaker4Marathon;

public sealed class GpxOverlayShapePlugin : IShapePlugin
{
    public string Name => "GPX競技データ表示";

    public bool IsExoShapeSupported => false;

    public bool IsExoMaskSupported => false;

    public IShapeParameter CreateShapeParameter(SharedDataStore? sharedData)
        => new GpxOverlayShapeParameter(sharedData);
}