using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace YukkuriMovieMaker4Marathon;

public readonly record struct GpxPoint(
    double ElapsedSeconds,
    double CumulativeKm,
    DateTimeOffset Time,
    double Lat,
    double Lon);

public readonly record struct GpxEvaluationResult(
    double TargetSeconds,
    double MatchedElapsedSeconds,
    double DisplayDistanceKm,
    DateTimeOffset MatchedTime,
    int MatchedIndex);

public readonly record struct GpxDistanceMarker(
    double DistanceKm,
    string Label,
    double Lat,
    double Lon);

public sealed class GpxTrackData
{
    private readonly List<GpxPoint> _points;

    public bool HasData => _points.Count > 0;

    public IReadOnlyList<GpxPoint> Points => _points;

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

        points.Add(new GpxPoint(0.0, 0.0, originTime, raw[0].Lat, raw[0].Lon));

        for (int i = 1; i < raw.Count; i++)
        {
            totalKm += HaversineKm(raw[i - 1].Lat, raw[i - 1].Lon, raw[i].Lat, raw[i].Lon);
            double elapsed = (raw[i].Time - originTime).TotalSeconds;
            points.Add(new GpxPoint(elapsed, totalKm, raw[i].Time, raw[i].Lat, raw[i].Lon));
        }

        return new GpxTrackData(points);
    }

    public GpxEvaluationResult Evaluate(
        long currentFrame,
        long durationFrames,
        double fps,
        double startTimeSeconds,
        double endTimeSeconds,
        double startDistanceKm,
        bool useGpxDistance = false)
    {
        if (!HasData)
            return new GpxEvaluationResult(startTimeSeconds, startTimeSeconds, startDistanceKm, DateTimeOffset.MinValue, -1);

        int startIndex = FindNearestIndex(startTimeSeconds);

        if (durationFrames <= 0 || fps <= 0)
        {
            var sp = _points[startIndex];
            double initialKm = useGpxDistance ? sp.CumulativeKm : startDistanceKm;
            return new GpxEvaluationResult(startTimeSeconds, sp.ElapsedSeconds, initialKm, sp.Time, startIndex);
        }

        double stepFrame = Math.Floor(Math.Max(0, currentFrame) / fps) * fps;
        double ratio = Math.Clamp(stepFrame / durationFrames, 0.0, 1.0);
        double targetSeconds = startTimeSeconds + (endTimeSeconds - startTimeSeconds) * ratio;

        int currentIndex = FindNearestIndex(targetSeconds);
        var startPoint = _points[startIndex];
        var currentPoint = _points[currentIndex];

        // オン時は計測時間に対応するGPXの累積距離をそのまま使用
        // オフ時はパターンA（開始時刻地点のGPX距離を基準にし、差分を開始距離へ加算）
        double displayKm = useGpxDistance
            ? currentPoint.CumulativeKm
            : startDistanceKm + (currentPoint.CumulativeKm - startPoint.CumulativeKm);

        return new GpxEvaluationResult(targetSeconds, currentPoint.ElapsedSeconds, displayKm, currentPoint.Time, currentIndex);
    }

    public GpxPoint FindNearest(double targetSeconds)
        => _points[FindNearestIndex(targetSeconds)];

    public int FindNearestIndex(double targetSeconds)
    {
        if (_points.Count == 1 || targetSeconds <= _points[0].ElapsedSeconds)
            return 0;

        if (targetSeconds >= _points[^1].ElapsedSeconds)
            return _points.Count - 1;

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
                return mid;
        }

        var prev = _points[lo - 1];
        var next = _points[lo];
        return Math.Abs(targetSeconds - prev.ElapsedSeconds) <= Math.Abs(next.ElapsedSeconds - targetSeconds)
            ? lo - 1
            : lo;
    }

    /// <summary>
    /// パターンAのオフセット後の距離基準で、指定間隔ごとの距離マーカー座標を線形補間で求める
    /// </summary>
    public List<GpxDistanceMarker> GetDistanceMarkers(
    double intervalKm,
    double startTimeSeconds,
    double startDistanceKm,
    bool useGpxDistance = false)
    {
        var markers = new List<GpxDistanceMarker>();
        if (!HasData || _points.Count < 2 || intervalKm <= 0.0)
            return markers;

        var startPoint = FindNearest(startTimeSeconds);
        double offset = useGpxDistance ? 0.0 : startDistanceKm - startPoint.CumulativeKm;
        double firstDisplayKm = _points[0].CumulativeKm + offset;

        int step = Math.Max(1, (int)Math.Floor(firstDisplayKm / intervalKm) + 1);
        double nextTargetKm = step * intervalKm;

        for (int i = 1; i < _points.Count; i++)
        {
            var prev = _points[i - 1];
            var curr = _points[i];
            double prevKm = prev.CumulativeKm + offset;
            double currKm = curr.CumulativeKm + offset;

            if (currKm <= prevKm)
                continue;

            while (nextTargetKm <= currKm)
            {
                if (nextTargetKm >= prevKm)
                {
                    double t = Math.Clamp((nextTargetKm - prevKm) / (currKm - prevKm), 0.0, 1.0);
                    double lat = prev.Lat + (curr.Lat - prev.Lat) * t;
                    double lon = prev.Lon + (curr.Lon - prev.Lon) * t;
                    string label = Math.Abs(nextTargetKm - Math.Round(nextTargetKm)) < 1e-6
                        ? ((int)Math.Round(nextTargetKm)).ToString(CultureInfo.InvariantCulture)
                        : nextTargetKm.ToString("0.#", CultureInfo.InvariantCulture);

                    markers.Add(new GpxDistanceMarker(nextTargetKm, label, lat, lon));
                }

                step++;
                nextTargetKm = step * intervalKm;
            }
        }

        return markers;
    }

    /// <summary>
    /// スタート／エンドタイムや開始距離のオフセットを使わず、
    /// コース全体（先頭〜末尾）に対して距離マーカー座標を算出する。
    /// markerTotalDistanceKm が 0 より大きい場合はその総距離をコース全体長に比例配分し、
    /// 0 の場合は GPX 全体の累積距離を基準にする。
    /// </summary>
    public List<GpxDistanceMarker> GetDistanceMarkersByTotalDistance(
        double intervalKm,
        double markerTotalDistanceKm)
    {
        var markers = new List<GpxDistanceMarker>();
        if (!HasData || _points.Count < 2 || intervalKm <= 0.0)
            return markers;

        double trackTotalKm = _points[^1].CumulativeKm;
        if (!double.IsFinite(trackTotalKm) || trackTotalKm <= 0.0)
            return markers;

        bool useCustomTotal = markerTotalDistanceKm > 0.0;
        double effectiveTotalKm = useCustomTotal ? markerTotalDistanceKm : trackTotalKm;

        int maxStep = (int)Math.Floor((effectiveTotalKm + 1e-9) / intervalKm);
        if (maxStep < 1)
            return markers;

        int segIndex = 1;
        for (int step = 1; step <= maxStep; step++)
        {
            double labelKm = step * intervalKm;
            double targetTrackKm = useCustomTotal
                ? trackTotalKm * (labelKm / markerTotalDistanceKm)
                : labelKm;

            while (segIndex < _points.Count - 1 && _points[segIndex].CumulativeKm < targetTrackKm)
                segIndex++;

            var prev = _points[segIndex - 1];
            var curr = _points[segIndex];
            double segLen = curr.CumulativeKm - prev.CumulativeKm;
            double t = segLen > 0.0
                ? Math.Clamp((targetTrackKm - prev.CumulativeKm) / segLen, 0.0, 1.0)
                : 0.0;

            double lat = prev.Lat + (curr.Lat - prev.Lat) * t;
            double lon = prev.Lon + (curr.Lon - prev.Lon) * t;
            string label = Math.Abs(labelKm - Math.Round(labelKm)) < 1e-6
                ? ((int)Math.Round(labelKm)).ToString(CultureInfo.InvariantCulture)
                : labelKm.ToString("0.#", CultureInfo.InvariantCulture);

            markers.Add(new GpxDistanceMarker(labelKm, label, lat, lon));
        }

        return markers;
    }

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

    public static string FormatRealTime(DateTimeOffset utcTime, string? format = "HH:mm:ss")
    {
        if (utcTime == DateTimeOffset.MinValue)
            return "--:--:--";

        var local = utcTime.ToLocalTime();
        var fmt = string.IsNullOrWhiteSpace(format) ? "HH:mm:ss" : format.Trim();
        try
        {
            return local.ToString(fmt, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
            return local.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }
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