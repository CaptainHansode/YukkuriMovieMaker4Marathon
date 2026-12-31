using System.IO;
using System.Numerics;
using System.Windows.Media;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using Color = System.Windows.Media.Color;

namespace YukkuriMovieMaker4Marathon;

public sealed class GpxOverlayShapeSource : IShapeSource
{
    private readonly IGraphicsDevicesAndContext _devices;
    private readonly GpxOverlayShapeParameter _param;
    private readonly IDWriteFactory _dwriteFactory;
    private ID2D1SolidColorBrush? _brush;
    private ID2D1SolidColorBrush? _decorationBrush;
    private ID2D1CommandList? _commandList;
    private ID2D1CommandList? _outlineCommandList;
    private ID2D1Effect? _opacityEffect;

    private string _cachedPath = string.Empty;
    private DateTime _cachedWriteUtc;
    private GpxTrackData? _cachedTrack;
    private string? _loadError;

    private RenderKey? _lastRenderKey;

    public ID2D1Image Output => _commandList ?? throw new ObjectDisposedException(nameof(GpxOverlayShapeSource));

    public GpxOverlayShapeSource(IGraphicsDevicesAndContext devices, GpxOverlayShapeParameter param)
    {
        _devices = devices;
        _param = param;
        _dwriteFactory = DWrite.DWriteCreateFactory<IDWriteFactory>();

        var dc = _devices.DeviceContext;
        _commandList = dc.CreateCommandList();
        dc.Target = _commandList;
        dc.BeginDraw();
        dc.Clear(new Color4(0, 0, 0, 0));
        dc.EndDraw();
        dc.Target = null;
        _commandList.Close();
    }

    public void Update(TimelineItemSourceDescription desc)
    {
        long frame = desc.ItemPosition.Frame;
        long length = desc.ItemDuration.Frame;
        int fps = desc.FPS;

        string text = ResolveDisplayText(frame, length, fps);
        float fontSize = (float)Math.Max(1.0, _param.FontSize.GetValue(frame, length, fps));
        string fontName = string.IsNullOrWhiteSpace(_param.FontName) ? "Yu Gothic UI" : _param.FontName;
        var key = new RenderKey(
            text,
            fontName,
            fontSize,
            _param.FontColor,
            _param.TextDecoration,
            _param.DecorationColor,
            (float)Math.Clamp(_param.DecorationWidth, 0.0, 50.0),
            _param.IsBold,
            _param.IsItalic,
            _param.IsUnderline,
            _param.IsStrikethrough,
            _param.TextAlign,
            (float)Math.Max(10.0, _param.LayoutWidth));

        if (_lastRenderKey == key)
            return;

        _lastRenderKey = key;
        Render(key);
    }

    private string ResolveDisplayText(long frame, long length, int fps)
    {
        var path = (_param.GpxFilePath ?? string.Empty).Trim().Trim('"');
        if (string.IsNullOrEmpty(path))
            return "GPX未設定";

        if (!File.Exists(path))
            return "GPX未検出";

        try
        {
            var writeUtc = File.GetLastWriteTimeUtc(path);
            if (_cachedTrack is null || _cachedPath != path || _cachedWriteUtc != writeUtc)
            {
                _cachedTrack = GpxTrackData.Load(path);
                _cachedPath = path;
                _cachedWriteUtc = writeUtc;
                _loadError = null;
            }
        }
        catch
        {
            _loadError = "GPX読込エラー";
            _cachedTrack = null;
        }

        if (_loadError is not null)
            return _loadError;

        if (_cachedTrack is null || !_cachedTrack.HasData)
            return "時刻データなし";

        double startSec = GpxTrackData.ParseTimeSeconds(_param.StartTimeText, 0.0);
        double endSec = GpxTrackData.ParseTimeSeconds(_param.EndTimeText, startSec);
        var result = _cachedTrack.Evaluate(frame, length, fps, startSec, endSec, _param.StartDistanceKm, _param.UseGpxStartDistance);

        return _param.DisplayMode switch
        {
            GpxDisplayMode.ElapsedTime => GpxTrackData.FormatTime(result.MatchedElapsedSeconds),
            GpxDisplayMode.RealTime => GpxTrackData.FormatRealTime(result.MatchedTime, _param.RealTimeFormat),
            _ => GpxTrackData.FormatDistance(result.DisplayDistanceKm, _param.DistanceDecimals, _param.DistanceUnit ?? "Km"),
        };
    }

    private void Render(RenderKey key)
    {
        var dc = _devices.DeviceContext;

        var textColor = ToColor4(key.Color);
        _brush ??= dc.CreateSolidColorBrush(textColor);
        _brush.Color = textColor;

        var weight = key.IsBold ? FontWeight.Bold : FontWeight.Normal;
        var style = key.IsItalic ? FontStyle.Italic : FontStyle.Normal;

        using var format = _dwriteFactory.CreateTextFormat(
            key.FontName,
            null,
            weight,
            style,
            FontStretch.Normal,
            key.FontSize,
            "ja-jp");

        format.WordWrapping = WordWrapping.NoWrap;
        format.TextAlignment = key.Align switch
        {
            GpxTextAlign.Left => TextAlignment.Leading,
            GpxTextAlign.Center => TextAlignment.Center,
            _ => TextAlignment.Trailing,
        };
        format.ParagraphAlignment = ParagraphAlignment.Near;

        using var layout = _dwriteFactory.CreateTextLayout(key.Text, format, key.LayoutWidth, Math.Max(key.FontSize * 2f, 200f));

        if (key.Text.Length > 0)
        {
            var range = new TextRange(0, key.Text.Length);
            if (key.IsUnderline)
                layout.SetUnderline(true, range);
            if (key.IsStrikethrough)
                layout.SetStrikethrough(true, range);
        }

        float height = Math.Max(layout.Metrics.Height, key.FontSize);
        var origin = new Vector2(-key.LayoutWidth / 2f, -height / 2f);

        // 旧CommandListを先に破棄して、古い参照を外す
        dc.Target = null;
        _commandList?.Dispose();
        _commandList = null;
        _opacityEffect?.SetInput(0, null, true);
        _outlineCommandList?.Dispose();
        _outlineCommandList = null;

        bool isLight = key.Decoration is GpxTextDecoration.ShadowLight
            or GpxTextDecoration.RoundBorderLight
            or GpxTextDecoration.SquareBorderLight;
        bool isShadow = key.Decoration is GpxTextDecoration.Shadow or GpxTextDecoration.ShadowLight;
        bool isBorder = key.Decoration is GpxTextDecoration.RoundBorder
            or GpxTextDecoration.RoundBorderLight
            or GpxTextDecoration.SquareBorder
            or GpxTextDecoration.SquareBorderLight;
        bool isRound = key.Decoration is GpxTextDecoration.RoundBorder or GpxTextDecoration.RoundBorderLight;

        float effectiveAlpha = (key.DecorationColor.A / 255f) * (isLight ? 0.5f : 1.0f);
        bool drawBorder = isBorder && key.DecorationWidth > 0f && effectiveAlpha > 0f;
        bool drawShadow = isShadow && key.DecorationWidth > 0f && effectiveAlpha > 0f;
        bool useOpacityEffect = drawBorder && effectiveAlpha < 0.999f;

        if (drawBorder || drawShadow)
        {
            var decoColor = useOpacityEffect || drawBorder
                ? ToColor4(key.DecorationColor with { A = 255 })
                : ToColor4(key.DecorationColor, isLight ? 0.5f : 1.0f);
            _decorationBrush ??= dc.CreateSolidColorBrush(decoColor);
            _decorationBrush.Color = decoColor;
        }

        // 半透明の縁取り時は不透明のまま一時CommandListに描き、Opacityエフェクトで一括透過
        if (useOpacityEffect && _decorationBrush is not null)
        {
            _outlineCommandList = dc.CreateCommandList();
            dc.Target = _outlineCommandList;
            dc.BeginDraw();
            try
            {
                dc.Clear(new Color4(0, 0, 0, 0));
                DrawBorderStamps(dc, origin, layout, _decorationBrush, key.DecorationWidth, isRound);
            }
            finally
            {
                dc.EndDraw();
                dc.Target = null;
            }
            _outlineCommandList.Close();

            _opacityEffect ??= new ID2D1Effect(dc.CreateEffect(EffectGuids.Opacity));
            _opacityEffect.SetInput(0, _outlineCommandList, true);
            _opacityEffect.SetValue(0, effectiveAlpha);
        }

        _commandList = dc.CreateCommandList();
        dc.Target = _commandList;
        dc.BeginDraw();
        try
        {
            dc.Clear(new Color4(0, 0, 0, 0));

            if (drawShadow && _decorationBrush is not null)
            {
                var shadowOrigin = new Vector2(origin.X + key.DecorationWidth, origin.Y + key.DecorationWidth);
                dc.DrawTextLayout(shadowOrigin, layout, _decorationBrush, DrawTextOptions.None);
            }
            else if (drawBorder && _decorationBrush is not null)
            {
                if (useOpacityEffect && _opacityEffect is not null)
                {
                    using var output = _opacityEffect.Output;
                    dc.DrawImage(output);
                }
                else
                {
                    DrawBorderStamps(dc, origin, layout, _decorationBrush, key.DecorationWidth, isRound);
                }
            }

            dc.DrawTextLayout(origin, layout, _brush, DrawTextOptions.EnableColorFont);
        }
        finally
        {
            dc.EndDraw();
            dc.Target = null;
        }
        _commandList.Close();
    }

    private static void DrawBorderStamps(
        ID2D1DeviceContext dc,
        Vector2 origin,
        IDWriteTextLayout layout,
        ID2D1Brush brush,
        float radius,
        bool isRound)
    {
        const float ringStep = 1.5f;
        for (float r = Math.Min(ringStep, radius); r < radius - 0.01f; r += ringStep)
        {
            if (isRound)
                DrawCircleRing(dc, origin, layout, brush, r);
            else
                DrawSquareRing(dc, origin, layout, brush, r);
        }

        if (isRound)
            DrawCircleRing(dc, origin, layout, brush, radius);
        else
            DrawSquareRing(dc, origin, layout, brush, radius);
    }

    private static void DrawCircleRing(
        ID2D1DeviceContext dc,
        Vector2 origin,
        IDWriteTextLayout layout,
        ID2D1Brush brush,
        float r)
    {
        int count = Math.Clamp((int)Math.Ceiling(2.0 * Math.PI * r / 1.25), 12, 64);
        for (int i = 0; i < count; i++)
        {
            double angle = (2.0 * Math.PI * i) / count;
            var offset = new Vector2(
                origin.X + r * (float)Math.Cos(angle),
                origin.Y + r * (float)Math.Sin(angle));
            dc.DrawTextLayout(offset, layout, brush, DrawTextOptions.None);
        }
    }

    private static void DrawSquareRing(
        ID2D1DeviceContext dc,
        Vector2 origin,
        IDWriteTextLayout layout,
        ID2D1Brush brush,
        float r)
    {
        int segments = Math.Clamp((int)Math.Ceiling((2.0 * r) / 1.5), 2, 32);
        for (int i = 0; i < segments; i++)
        {
            float t = -r + (2f * r * i / segments);
            dc.DrawTextLayout(new Vector2(origin.X + t, origin.Y - r), layout, brush, DrawTextOptions.None);
            dc.DrawTextLayout(new Vector2(origin.X + r, origin.Y + t), layout, brush, DrawTextOptions.None);
            dc.DrawTextLayout(new Vector2(origin.X - t, origin.Y + r), layout, brush, DrawTextOptions.None);
            dc.DrawTextLayout(new Vector2(origin.X - r, origin.Y - t), layout, brush, DrawTextOptions.None);
        }
    }

    private static Color4 ToColor4(Color c, float alphaMultiplier = 1.0f) => new(
        c.R / 255f,
        c.G / 255f,
        c.B / 255f,
        (c.A / 255f) * alphaMultiplier);

    public void Dispose()
    {
        _commandList?.Dispose();
        _commandList = null;
        _opacityEffect?.SetInput(0, null, true);
        _opacityEffect?.Dispose();
        _opacityEffect = null;
        _outlineCommandList?.Dispose();
        _outlineCommandList = null;
        _decorationBrush?.Dispose();
        _decorationBrush = null;
        _brush?.Dispose();
        _brush = null;
        _dwriteFactory.Dispose();
    }

    private readonly record struct RenderKey(
        string Text,
        string FontName,
        float FontSize,
        Color Color,
        GpxTextDecoration Decoration,
        Color DecorationColor,
        float DecorationWidth,
        bool IsBold,
        bool IsItalic,
        bool IsUnderline,
        bool IsStrikethrough,
        GpxTextAlign Align,
        float LayoutWidth);
}