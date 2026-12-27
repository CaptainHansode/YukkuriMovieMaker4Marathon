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
    private ID2D1CommandList? _commandList;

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

        // 初回Draw前に参照されても安全なよう空のCommandListを用意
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
            _param.IsBold,
            _param.IsItalic,
            _param.IsUnderline,
            _param.IsStrikethrough,
            _param.TextAlign,
            (float)Math.Max(10.0, _param.LayoutWidth));

        // 1秒（fpsフレーム）間の同じ表示内容・同じスタイルの場合は再描画をスキップ
        if (_lastRenderKey == key)
            return;

        _lastRenderKey = key;
        Render(key);
    }

    private string ResolveDisplayText(long frame, long length, int fps)
    {
        var path = _param.GpxFilePath?.Trim() ?? string.Empty;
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
        var result = _cachedTrack.Evaluate(frame, length, fps, startSec, endSec, _param.StartDistanceKm);

        return _param.DisplayMode == GpxDisplayMode.ElapsedTime
            ? GpxTrackData.FormatTime(result.MatchedElapsedSeconds)
            : GpxTrackData.FormatDistance(result.DisplayDistanceKm, _param.DistanceDecimals, _param.DistanceUnit ?? "Km");
    }

    private void Render(RenderKey key)
    {
        var dc = _devices.DeviceContext;

        var d2dColor = new Color4(
            key.Color.R / 255f,
            key.Color.G / 255f,
            key.Color.B / 255f,
            key.Color.A / 255f);

        _brush ??= dc.CreateSolidColorBrush(d2dColor);
        _brush.Color = d2dColor;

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

        dc.Target = null;
        _commandList?.Dispose();
        _commandList = dc.CreateCommandList();
        dc.Target = _commandList;
        dc.BeginDraw();
        try
        {
            dc.Clear(new Color4(0, 0, 0, 0));
            dc.DrawTextLayout(origin, layout, _brush, DrawTextOptions.EnableColorFont);
        }
        finally
        {
            dc.EndDraw();
            dc.Target = null;
        }
        _commandList.Close();
    }

    public void Dispose()
    {
        _commandList?.Dispose();
        _commandList = null;
        _brush?.Dispose();
        _brush = null;
        _dwriteFactory.Dispose();
    }

    private readonly record struct RenderKey(
        string Text,
        string FontName,
        float FontSize,
        Color Color,
        bool IsBold,
        bool IsItalic,
        bool IsUnderline,
        bool IsStrikethrough,
        GpxTextAlign Align,
        float LayoutWidth);
}