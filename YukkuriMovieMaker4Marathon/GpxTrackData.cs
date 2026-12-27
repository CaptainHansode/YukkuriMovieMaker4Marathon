using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace YukkuriMovieMaker4Marathon;

public readonly record struct GpxPoint(double ElapsedSeconds, double CumulativeKm);

public readonly record struct GpxEvaluationResult(
    double TargetSeconds,
    double MatchedElapsedSeconds,
    double DisplayDistanceKm);

public sealed class GpxTrackData
{
    private readonly List<GpxPoint> _points;

    public bool HasData => _points.Count > 0;

    private GpxTrackData(List<GpxPoint> points)
    {
        _points = points;
    }

    public static GpxTrackData Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new GpxTrackData([]);

        var doc = XDocument.Load(filePath);
        var raw = new List<(DateTimeOffset Time, double Lat, double Lon)>();

        foreach (var pt in doc.Descendants().Where(e => e.Name.LocalName == "trkpt"))
        {
            var latAttr = pt.Attribute("lat")?.Value;
            var lonAttr = pt.Attribute("lon")?.Value;
            var timeText = pt.Elements().FirstOrDefault(e => e.Name.LocalName == "time")?.Value;

            if (latAttr is null || lonAttr is null || timeText is null)
                continue;

            if (!double.TryParse(latAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
                !double.TryParse(lonAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon) ||
                !DateTimeOffset.TryParse(
                    timeText,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var time))
            {
                continue;
            }

            raw.Add((time, lat, lon));
        }

        if (raw.Count == 0)
            return new GpxTrackData([]);

        raw.Sort((a, b) => a.Time.CompareTo(b.Time));

        var points = new List<GpxPoint>(raw.Count);
        var originTime = raw[0].Time;
        double totalKm = 0.0;

        points.Add(new GpxPoint(0.0, 0.0));

        for (int i = 1; i < raw.Count; i++)
        {
            totalKm += HaversineKm(raw[i - 1].Lat, raw[i - 1].Lon, raw[i].Lat, raw[i].Lon);
            double elapsed = (raw[i].Time - originTime).TotalSeconds;
            points.Add(new GpxPoint(elapsed, totalKm));
        }

        return new GpxTrackData(points);
    }

    public GpxEvaluationResult Evaluate(
        long currentFrame,
        long durationFrames,
        double fps,
        double startTimeSeconds,
        double endTimeSeconds,
        double startDistanceKm)
    {
        if (!HasData || durationFrames <= 0 || fps <= 0)
            return new GpxEvaluationResult(startTimeSeconds, startTimeSeconds, startDistanceKm);

        double stepFrame = Math.Floor(Math.Max(0, currentFrame) / fps) * fps;
        double ratio = Math.Clamp(stepFrame / durationFrames, 0.0, 1.0);
        double targetSeconds = startTimeSeconds + (endTimeSeconds - startTimeSeconds) * ratio;

        var startPoint = FindNearest(startTimeSeconds);
        var currentPoint = FindNearest(targetSeconds);

        // パターンA: 開始時刻地点のGPX距離を基準(0)にし、進んだ差分を開始距離へ加算
        double displayKm = startDistanceKm + (currentPoint.CumulativeKm - startPoint.CumulativeKm);

        return new GpxEvaluationResult(targetSeconds, currentPoint.ElapsedSeconds, displayKm);
    }

    public GpxPoint FindNearest(double targetSeconds)
    {
        if (_points.Count == 1 || targetSeconds <= _points[0].ElapsedSeconds)
            return _points[0];

        if (targetSeconds >= _points[^1].ElapsedSeconds)
            return _points[^1];

        int lo = 0;
        int hi = _points.Count - 1;

        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) / 2);
            double val = _points[mid].ElapsedSeconds;

            if (val < targetSeconds)
                lo = mid + 1;
            else if (val > targetSeconds)
                hi = mid - 1;
            else
                return _points[mid];
        }

        var prev = _points[lo - 1];
        var next = _points[lo];
        return Math.Abs(targetSeconds - prev.ElapsedSeconds) <= Math.Abs(next.ElapsedSeconds - targetSeconds)
            ? prev
            : next;
    }

    /// <summary>
    /// "HH:mm:ss" / "mm:ss" / 秒数（24時間超も対応）を秒に変換
    /// </summary>
    public static double ParseTimeSeconds(string? text, double fallback = 0.0)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;

        var parts = text.Trim().Split(':');
        if (parts.Length == 1 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var secOnly))
            return Math.Max(0.0, secOnly);

        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var m2) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var s2))
            return Math.Max(0.0, m2 * 60.0 + s2);

        if (parts.Length == 3 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var h3) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var m3) &&
            double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var s3))
            return Math.Max(0.0, h3 * 3600.0 + m3 * 60.0 + s3);

        return fallback;
    }

    public static string FormatTime(double seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Round(Math.Max(0.0, seconds)));
        return $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    public static string FormatDistance(double km, int decimals, string unit)
    {
        var clamped = Math.Clamp(decimals, 0, 3);
        return $"{km.ToString($"F{clamped}", CultureInfo.InvariantCulture)}{unit}";
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadiusKm = 6371.0;
        double dLat = DegreesToRadians(lat2 - lat1);
        double dLon = DegreesToRadians(lon2 - lon1);
        double rLat1 = DegreesToRadians(lat1);
        double rLat2 = DegreesToRadians(lat2);

        double sinLat = Math.Sin(dLat / 2.0);
        double sinLon = Math.Sin(dLon / 2.0);
        double a = Math.Clamp(sinLat * sinLat + Math.Cos(rLat1) * Math.Cos(rLat2) * sinLon * sinLon, 0.0, 1.0);
        double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
        return earthRadiusKm * c;
    }

    private static double DegreesToRadians(double deg) => deg * (Math.PI / 180.0);
}