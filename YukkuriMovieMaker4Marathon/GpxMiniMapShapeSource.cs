using System.IO;
using System.Numerics;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Player.Video;
using Color = System.Windows.Media.Color;

namespace YukkuriMovieMaker4Marathon;

public sealed class GpxMiniMapShapeSource : IShapeSource
{
    private readonly IGraphicsDevicesAndContext _devices;
    private readonly GpxMiniMapShapeParameter _param;
    private readonly IDWriteFactory _dwriteFactory;
    private readonly ID2D1StrokeStyle _roundStrokeStyle;

    private ID2D1SolidColorBrush? _courseBrush;
    private ID2D1SolidColorBrush? _passedBrush;
    private ID2D1SolidColorBrush? _dotBrush;
    private ID2D1SolidColorBrush? _dotBorderBrush;
    private ID2D1SolidColorBrush? _markerFillBrush;
    private ID2D1SolidColorBrush? _markerBorderBrush;
    private ID2D1SolidColorBrush? _markerTextBrush;

    private ID2D1CommandList? _commandList;
    private ID2D1PathGeometry? _fullGeometry;
    private ID2D1PathGeometry? _passedGeometry;

    private string _cachedPath = string.Empty;
    private DateTime _cachedWriteUtc;
    private GpxTrackData? _cachedTrack;
    private string? _loadError;

    private ProjectionKey? _lastProjectionKey;
    private Vector2[] _projectedPoints = [];
    private ProjectedMarker[] _projectedMarkers = [];
    private int _lastPassedIndex = -1;

    private RenderKey? _lastRenderKey;

    public ID2D1Image Output => _commandList ?? throw new ObjectDisposedException(nameof(GpxMiniMapShapeSource));

    public GpxMiniMapShapeSource(IGraphicsDevicesAndContext devices, GpxMiniMapShapeParameter param)
    {
        _devices = devices;
        _param = param;
        _dwriteFactory = DWrite.DWriteCreateFactory<IDWriteFactory>();
        _roundStrokeStyle = _devices.D2D.Factory.CreateStrokeStyle(new StrokeStyleProperties
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            DashCap = CapStyle.Round,
            LineJoin = LineJoin.Round,
        });

        var dc = _devices.DeviceContext;
        using var prevTarget = dc.Target;
        var initialCmd = dc.CreateCommandList();
        try
        {
            dc.Target = initialCmd;
            dc.BeginDraw();
            try
            {
                dc.Clear(new Color4(0, 0, 0, 0));
            }
            finally
            {
                try
                {
                    dc.EndDraw();
                }
                finally
                {
                    dc.Target = prevTarget;
                }
            }
            initialCmd.Close();
        }
        catch
        {
            initialCmd.Dispose();
            throw;
        }

        _commandList = initialCmd;
    }

    public void Update(TimelineItemSourceDescription desc)
    {
        long frame = desc.ItemPosition.Frame;
        long length = desc.ItemDuration.Frame;
        int fps = desc.FPS;

        var path = (_param.GpxFilePath ?? string.Empty).Trim().Trim('"');
        string? statusMessage = EnsureTrackLoaded(path);

        float mapWidth = (float)Math.Clamp(_param.MapWidth, 50.0, 2000.0);
        float mapHeight = (float)Math.Clamp(_param.MapHeight, 50.0, 2000.0);
        float padding = (float)Math.Clamp(_param.Padding, 0.0, 300.0);
        double startSec = GpxTrackData.ParseTimeSeconds(_param.StartTimeText, 0.0);
        double endSec = GpxTrackData.ParseTimeSeconds(_param.EndTimeText, startSec);
        double startKm = _param.StartDistanceKm;

        double markerTotalKm = Math.Clamp(_param.MarkerTotalDistanceKm, 0.0, 1000.0);

        int matchedIndex = -1;
        if (statusMessage is null && _cachedTrack is not null)
        {
            EnsureProjection(path, mapWidth, mapHeight, padding, _param.MarkerInterval, markerTotalKm);
            var eval = _cachedTrack.Evaluate(frame, length, fps, startSec, endSec, startKm);
            matchedIndex = eval.MatchedIndex;
        }

        var fontName = string.IsNullOrWhiteSpace(_param.MarkerFontName) ? "Yu Gothic UI" : _param.MarkerFontName;
        var key = new RenderKey(
            statusMessage ?? string.Empty,
            path,
            _cachedWriteUtc,
            matchedIndex,
            mapWidth,
            mapHeight,
            padding,
            (float)Math.Clamp(_param.LineWidth, 0.5, 100.0),
            _param.CourseColor,
            _param.HighlightPassed,
            _param.PassedColor,
            (float)Math.Clamp(_param.DotRadius, 1.0, 100.0),
            (float)Math.Clamp(_param.DotBorderWidth, 0.0, 30.0),
            _param.DotColor,
            _param.DotBorderColor,
            _param.MarkerInterval,
            (float)Math.Clamp(_param.MarkerRadius, 2.0, 80.0),
            (float)Math.Clamp(_param.MarkerBorderWidth, 0.0, 20.0),
            _param.MarkerFillColor,
            _param.MarkerBorderColor,
            _param.MarkerTextColor,
            fontName,
            (float)Math.Clamp(_param.MarkerFontSize, 4.0, 100.0),
            markerTotalKm);

        if (_lastRenderKey == key)
            return;

        if (statusMessage is not null)
            RenderStatus(statusMessage);
        else
            RenderMap(key);

        _lastRenderKey = key;
    }

    private string? EnsureTrackLoaded(string path)
    {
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
                _lastProjectionKey = null;
            }
        }
        catch
        {
            _loadError = "GPX読込エラー";
            _cachedTrack = null;
            _lastProjectionKey = null;
        }

        if (_loadError is not null)
            return _loadError;

        if (_cachedTrack is null || !_cachedTrack.HasData)
            return "時刻データなし";

        return null;
    }

    private void EnsureProjection(
        string path,
        float mapWidth,
        float mapHeight,
        float padding,
        GpxMarkerInterval markerInterval,
        double markerTotalKm)
    {
        var projKey = new ProjectionKey(path, _cachedWriteUtc, mapWidth, mapHeight, padding, markerInterval, markerTotalKm);
        if (_lastProjectionKey == projKey || _cachedTrack is null)
            return;

        _lastProjectionKey = projKey;
        var points = _cachedTrack.Points;

        bool hasValid = false;
        double minLat = double.MaxValue, maxLat = double.MinValue;
        double minLon = double.MaxValue, maxLon = double.MinValue;

        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (!double.IsFinite(p.Lat) || !double.IsFinite(p.Lon))
                continue;

            hasValid = true;
            if (p.Lat < minLat) minLat = p.Lat;
            if (p.Lat > maxLat) maxLat = p.Lat;
            if (p.Lon < minLon) minLon = p.Lon;
            if (p.Lon > maxLon) maxLon = p.Lon;
        }

        if (!hasValid)
        {
            _projectedPoints = [];
            _projectedMarkers = [];
            _fullGeometry?.Dispose();
            _fullGeometry = null;
            _passedGeometry?.Dispose();
            _passedGeometry = null;
            _lastPassedIndex = -1;
            return;
        }

        double centerLat = (minLat + maxLat) * 0.5;
        double centerLon = (minLon + maxLon) * 0.5;
        double cosLat = Math.Cos(centerLat * (Math.PI / 180.0));

        double minX = double.MaxValue, maxX = double.MinValue;
        double minY = double.MaxValue, maxY = double.MinValue;

        var rawXY = new (double X, double Y)[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (!double.IsFinite(p.Lat) || !double.IsFinite(p.Lon))
            {
                rawXY[i] = (double.NaN, double.NaN);
                continue;
            }

            double x = (p.Lon - centerLon) * cosLat;
            double y = -(p.Lat - centerLat);
            rawXY[i] = (x, y);
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }

        double spanX = Math.Max(maxX - minX, 1e-9);
        double spanY = Math.Max(maxY - minY, 1e-9);
        double midX = (minX + maxX) * 0.5;
        double midY = (minY + maxY) * 0.5;

        double innerW = Math.Max(1.0, mapWidth - padding * 2.0);
        double innerH = Math.Max(1.0, mapHeight - padding * 2.0);
        double scale = Math.Min(innerW / spanX, innerH / spanY);

        _projectedPoints = new Vector2[points.Count];
        for (int i = 0; i < points.Count; i++)
        {
            if (!double.IsFinite(rawXY[i].X) || !double.IsFinite(rawXY[i].Y))
            {
                _projectedPoints[i] = new Vector2(float.NaN, float.NaN);
                continue;
            }

            _projectedPoints[i] = new Vector2(
                (float)((rawXY[i].X - midX) * scale),
                (float)((rawXY[i].Y - midY) * scale));
        }

        double intervalKm = markerInterval switch
        {
            GpxMarkerInterval.Km1 => 1.0,
            GpxMarkerInterval.Km2 => 2.0,
            GpxMarkerInterval.Km5 => 5.0,
            _ => 0.0,
        };

        var markers = _cachedTrack.GetDistanceMarkersByTotalDistance(intervalKm, markerTotalKm);
        var projectedMarkers = new List<ProjectedMarker>(markers.Count);
        for (int i = 0; i < markers.Count; i++)
        {
            if (!double.IsFinite(markers[i].Lat) || !double.IsFinite(markers[i].Lon))
                continue;

            double mx = (markers[i].Lon - centerLon) * cosLat;
            double my = -(markers[i].Lat - centerLat);
            var pos = new Vector2((float)((mx - midX) * scale), (float)((my - midY) * scale));
            if (float.IsFinite(pos.X) && float.IsFinite(pos.Y))
                projectedMarkers.Add(new ProjectedMarker(markers[i].Label, pos));
        }
        _projectedMarkers = projectedMarkers.ToArray();

        _fullGeometry?.Dispose();
        _fullGeometry = BuildPolylineGeometry(_projectedPoints, _projectedPoints.Length - 1);

        _passedGeometry?.Dispose();
        _passedGeometry = null;
        _lastPassedIndex = -1;
    }

    private void EnsurePassedGeometry(int matchedIndex)
    {
        if (matchedIndex == _lastPassedIndex)
            return;

        _passedGeometry?.Dispose();
        _passedGeometry = matchedIndex >= 1
            ? BuildPolylineGeometry(_projectedPoints, matchedIndex)
            : null;
        _lastPassedIndex = matchedIndex;
    }

    private ID2D1PathGeometry? BuildPolylineGeometry(Vector2[] pts, int endIndexInclusive)
    {
        int count = Math.Min(endIndexInclusive + 1, pts.Length);
        if (count < 2)
            return null;

        var valid = new List<Vector2>(count);
        for (int i = 0; i < count; i++)
        {
            if (float.IsFinite(pts[i].X) && float.IsFinite(pts[i].Y))
                valid.Add(pts[i]);
        }

        if (valid.Count < 2)
            return null;

        var geometry = _devices.D2D.Factory.CreatePathGeometry();
        using (var sink = geometry.Open())
        {
            sink.BeginFigure(valid[0], FigureBegin.Hollow);
            sink.AddLines(valid.GetRange(1, valid.Count - 1).ToArray());
            sink.EndFigure(FigureEnd.Open);
            sink.Close();
        }

        return geometry;
    }

    private void RenderMap(RenderKey key)
    {
        var dc = _devices.DeviceContext;

        if (key.HighlightPassed)
            EnsurePassedGeometry(key.MatchedIndex);

        EnsureBrush(ref _courseBrush, dc, key.CourseColor);
        EnsureBrush(ref _passedBrush, dc, key.PassedColor);
        EnsureBrush(ref _dotBrush, dc, key.DotColor);
        EnsureBrush(ref _dotBorderBrush, dc, key.DotBorderColor);
        EnsureBrush(ref _markerFillBrush, dc, key.MarkerFillColor);
        EnsureBrush(ref _markerBorderBrush, dc, key.MarkerBorderColor);
        EnsureBrush(ref _markerTextBrush, dc, key.MarkerTextColor);

        using var prevTarget = dc.Target;
        var newCmd = dc.CreateCommandList();
        try
        {
            dc.Target = newCmd;
            dc.BeginDraw();
            try
            {
                dc.Clear(new Color4(0, 0, 0, 0));

                // 1. コース全体（未通過色）
                if (_fullGeometry is not null && _courseBrush is not null)
                    dc.DrawGeometry(_fullGeometry, _courseBrush, key.LineWidth, _roundStrokeStyle);

                // 2. 通過済み区間
                if (key.HighlightPassed && _passedGeometry is not null && _passedBrush is not null)
                    dc.DrawGeometry(_passedGeometry, _passedBrush, key.LineWidth, _roundStrokeStyle);

                // 3. 距離マーカー
                if (key.MarkerInterval != GpxMarkerInterval.None &&
                    _projectedMarkers.Length > 0 &&
                    _markerFillBrush is not null &&
                    _markerBorderBrush is not null &&
                    _markerTextBrush is not null)
                {
                    using var markerFormat = _dwriteFactory.CreateTextFormat(
                        key.MarkerFontName,
                        null,
                        FontWeight.Bold,
                        FontStyle.Normal,
                        FontStretch.Normal,
                        key.MarkerFontSize,
                        "ja-jp");
                    markerFormat.WordWrapping = WordWrapping.NoWrap;
                    markerFormat.TextAlignment = TextAlignment.Center;
                    markerFormat.ParagraphAlignment = ParagraphAlignment.Center;

                    float boxSize = Math.Max(key.MarkerRadius * 2f, key.MarkerFontSize * 2f);
                    for (int i = 0; i < _projectedMarkers.Length; i++)
                    {
                        var marker = _projectedMarkers[i];
                        var ellipse = new Ellipse(marker.Position, key.MarkerRadius, key.MarkerRadius);
                        dc.FillEllipse(ellipse, _markerFillBrush);
                        if (key.MarkerBorderWidth > 0f)
                            dc.DrawEllipse(ellipse, _markerBorderBrush, key.MarkerBorderWidth);

                        using var textLayout = _dwriteFactory.CreateTextLayout(marker.Label, markerFormat, boxSize, boxSize);
                        var textOrigin = new Vector2(marker.Position.X - boxSize / 2f, marker.Position.Y - boxSize / 2f);
                        dc.DrawTextLayout(textOrigin, textLayout, _markerTextBrush, DrawTextOptions.None);
                    }
                }

                // 4. 現在地ドット（最前面）
                if (key.MatchedIndex >= 0 &&
                    key.MatchedIndex < _projectedPoints.Length &&
                    _dotBrush is not null &&
                    _dotBorderBrush is not null)
                {
                    var pos = _projectedPoints[key.MatchedIndex];
                    if (float.IsFinite(pos.X) && float.IsFinite(pos.Y))
                    {
                        var dot = new Ellipse(pos, key.DotRadius, key.DotRadius);
                        dc.FillEllipse(dot, _dotBrush);
                        if (key.DotBorderWidth > 0f)
                            dc.DrawEllipse(dot, _dotBorderBrush, key.DotBorderWidth);
                    }
                }
            }
            finally
            {
                try
                {
                    dc.EndDraw();
                }
                finally
                {
                    dc.Target = prevTarget;
                }
            }
            newCmd.Close();
        }
        catch
        {
            newCmd.Dispose();
            throw;
        }

        _commandList?.Dispose();
        _commandList = newCmd;
    }

    private void RenderStatus(string message)
    {
        var dc = _devices.DeviceContext;
        EnsureBrush(ref _markerTextBrush, dc, System.Windows.Media.Colors.White);

        using var format = _dwriteFactory.CreateTextFormat(
            "Yu Gothic UI",
            null,
            FontWeight.Bold,
            FontStyle.Normal,
            FontStretch.Normal,
            24f,
            "ja-jp");
        format.WordWrapping = WordWrapping.NoWrap;
        format.TextAlignment = TextAlignment.Center;
        format.ParagraphAlignment = ParagraphAlignment.Center;

        const float w = 360f;
        const float h = 80f;
        using var layout = _dwriteFactory.CreateTextLayout(message, format, w, h);

        using var prevTarget = dc.Target;
        var newCmd = dc.CreateCommandList();
        try
        {
            dc.Target = newCmd;
            dc.BeginDraw();
            try
            {
                dc.Clear(new Color4(0, 0, 0, 0));
                if (_markerTextBrush is not null)
                    dc.DrawTextLayout(new Vector2(-w / 2f, -h / 2f), layout, _markerTextBrush, DrawTextOptions.None);
            }
            finally
            {
                try
                {
                    dc.EndDraw();
                }
                finally
                {
                    dc.Target = prevTarget;
                }
            }
            newCmd.Close();
        }
        catch
        {
            newCmd.Dispose();
            throw;
        }

        _commandList?.Dispose();
        _commandList = newCmd;
    }

    private static void EnsureBrush(ref ID2D1SolidColorBrush? brush, ID2D1DeviceContext dc, Color color)
    {
        var c4 = new Color4(color.R / 255f, color.G / 255f, color.B / 255f, color.A / 255f);
        if (brush is null)
            brush = dc.CreateSolidColorBrush(c4);
        else
            brush.Color = c4;
    }

    public void Dispose()
    {
        _commandList?.Dispose();
        _commandList = null;
        _passedGeometry?.Dispose();
        _passedGeometry = null;
        _fullGeometry?.Dispose();
        _fullGeometry = null;
        _roundStrokeStyle.Dispose();

        _courseBrush?.Dispose();
        _passedBrush?.Dispose();
        _dotBrush?.Dispose();
        _dotBorderBrush?.Dispose();
        _markerFillBrush?.Dispose();
        _markerBorderBrush?.Dispose();
        _markerTextBrush?.Dispose();

        _dwriteFactory.Dispose();
    }

    private readonly record struct ProjectedMarker(string Label, Vector2 Position);

    private readonly record struct ProjectionKey(
        string Path,
        DateTime WriteUtc,
        float MapWidth,
        float MapHeight,
        float Padding,
        GpxMarkerInterval MarkerInterval,
        double MarkerTotalKm);

    private readonly record struct RenderKey(
        string StatusMessage,
        string Path,
        DateTime WriteUtc,
        int MatchedIndex,
        float MapWidth,
        float MapHeight,
        float Padding,
        float LineWidth,
        Color CourseColor,
        bool HighlightPassed,
        Color PassedColor,
        float DotRadius,
        float DotBorderWidth,
        Color DotColor,
        Color DotBorderColor,
        GpxMarkerInterval MarkerInterval,
        float MarkerRadius,
        float MarkerBorderWidth,
        Color MarkerFillColor,
        Color MarkerBorderColor,
        Color MarkerTextColor,
        string MarkerFontName,
        float MarkerFontSize,
        double MarkerTotalKm);
}