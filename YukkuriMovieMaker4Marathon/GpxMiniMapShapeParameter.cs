using System.ComponentModel.DataAnnotations;
using System.Windows.Media;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;

namespace YukkuriMovieMaker4Marathon;

public enum GpxMarkerInterval
{
    [Display(Name = "なし")]
    None,

    [Display(Name = "1kmごと")]
    Km1,

    [Display(Name = "2kmごと")]
    Km2,

    [Display(Name = "5kmごと")]
    Km5,
}

public sealed class GpxMiniMapShapeParameter : ShapeParameterBase
{
    private string _gpxFilePath = string.Empty;
    private string _startTimeText = "0:00:00";
    private string _endTimeText = "1:00:00";
    private double _startDistanceKm = 0.0;

    private double _mapWidth = 420.0;
    private double _mapHeight = 420.0;
    private double _padding = 28.0;

    private double _lineWidth = 8.0;
    private Color _courseColor = Color.FromRgb(0xFF, 0xD6, 0x00);
    private bool _highlightPassed = true;
    private Color _passedColor = Color.FromRgb(0x00, 0xE5, 0xFF);

    private double _dotRadius = 11.0;
    private double _dotBorderWidth = 3.0;
    private Color _dotColor = Color.FromRgb(0xFF, 0x3B, 0x30);
    private Color _dotBorderColor = Colors.White;

    private GpxMarkerInterval _markerInterval = GpxMarkerInterval.Km1;
    private double _markerRadius = 12.0;
    private double _markerBorderWidth = 2.0;
    private Color _markerFillColor = Colors.Black;
    private Color _markerBorderColor = Colors.White;
    private Color _markerTextColor = Colors.White;
    private string _markerFontName = "Yu Gothic UI";
    private double _markerFontSize = 13.0;

    private double _markerTotalDistanceKm = 0.0;

    [Display(GroupName = "GPX・同期", Name = "GPXファイル")]
    [TextEditor(AcceptsReturn = false)]
    public string GpxFilePath { get => _gpxFilePath; set => Set(ref _gpxFilePath, value); }

    [Display(GroupName = "GPX・同期", Name = "スタートタイム", Description = "HH:mm:ss / mm:ss / 秒数")]
    [TextEditor(AcceptsReturn = false)]
    public string StartTimeText { get => _startTimeText; set => Set(ref _startTimeText, value); }

    [Display(GroupName = "GPX・同期", Name = "エンドタイム", Description = "HH:mm:ss / mm:ss / 秒数")]
    [TextEditor(AcceptsReturn = false)]
    public string EndTimeText { get => _endTimeText; set => Set(ref _endTimeText, value); }

    [Display(GroupName = "GPX・同期", Name = "開始距離")]
    [TextBoxSlider("F2", "km", 0.0, 100.0)]
    [Range(0.0, 1000.0)]
    public double StartDistanceKm { get => _startDistanceKm; set => Set(ref _startDistanceKm, value); }

    [Display(GroupName = "マップサイズ", Name = "幅")]
    [TextBoxSlider("F0", "px", 100.0, 1000.0)]
    [Range(50.0, 2000.0)]
    public double MapWidth { get => _mapWidth; set => Set(ref _mapWidth, value); }

    [Display(GroupName = "マップサイズ", Name = "高さ")]
    [TextBoxSlider("F0", "px", 100.0, 1000.0)]
    [Range(50.0, 2000.0)]
    public double MapHeight { get => _mapHeight; set => Set(ref _mapHeight, value); }

    [Display(GroupName = "マップサイズ", Name = "余白")]
    [TextBoxSlider("F0", "px", 0.0, 100.0)]
    [Range(0.0, 300.0)]
    public double Padding { get => _padding; set => Set(ref _padding, value); }

    [Display(GroupName = "コース線", Name = "線の太さ")]
    [TextBoxSlider("F1", "px", 1.0, 30.0)]
    [Range(0.5, 100.0)]
    public double LineWidth { get => _lineWidth; set => Set(ref _lineWidth, value); }

    [Display(GroupName = "コース線", Name = "コース色（未通過）")]
    [ColorPicker]
    public Color CourseColor { get => _courseColor; set => Set(ref _courseColor, value); }

    [Display(GroupName = "コース線", Name = "通過済みを色分け")]
    [ToggleSlider]
    public bool HighlightPassed { get => _highlightPassed; set => Set(ref _highlightPassed, value); }

    [Display(GroupName = "コース線", Name = "通過済み色")]
    [ColorPicker]
    public Color PassedColor { get => _passedColor; set => Set(ref _passedColor, value); }

    [Display(GroupName = "現在地ドット", Name = "半径")]
    [TextBoxSlider("F1", "px", 3.0, 30.0)]
    [Range(1.0, 100.0)]
    public double DotRadius { get => _dotRadius; set => Set(ref _dotRadius, value); }

    [Display(GroupName = "現在地ドット", Name = "枠の太さ")]
    [TextBoxSlider("F1", "px", 0.0, 10.0)]
    [Range(0.0, 30.0)]
    public double DotBorderWidth { get => _dotBorderWidth; set => Set(ref _dotBorderWidth, value); }

    [Display(GroupName = "現在地ドット", Name = "ドット色")]
    [ColorPicker]
    public Color DotColor { get => _dotColor; set => Set(ref _dotColor, value); }

    [Display(GroupName = "現在地ドット", Name = "枠色")]
    [ColorPicker]
    public Color DotBorderColor { get => _dotBorderColor; set => Set(ref _dotBorderColor, value); }

    [Display(GroupName = "距離マーカー", Name = "表示間隔")]
    [EnumComboBox]
    public GpxMarkerInterval MarkerInterval { get => _markerInterval; set => Set(ref _markerInterval, value); }

    [Display(GroupName = "距離マーカー", Name = "マーカー総距離", Description = "コース全体の総距離。0の場合はGPX全体長を基準にし、0より大きい場合はこの総距離をコース全体に比例配分します（スタート／エンドタイム・開始距離の影響を受けません）")]
    [TextBoxSlider("F2", "km", 0.0, 50.0)]
    [Range(0.0, 1000.0)]
    public double MarkerTotalDistanceKm { get => _markerTotalDistanceKm; set => Set(ref _markerTotalDistanceKm, value); }

    [Display(GroupName = "距離マーカー", Name = "半径")]
    [TextBoxSlider("F1", "px", 6.0, 30.0)]
    [Range(2.0, 80.0)]
    public double MarkerRadius { get => _markerRadius; set => Set(ref _markerRadius, value); }

    [Display(GroupName = "距離マーカー", Name = "枠の太さ")]
    [TextBoxSlider("F1", "px", 0.0, 8.0)]
    [Range(0.0, 20.0)]
    public double MarkerBorderWidth { get => _markerBorderWidth; set => Set(ref _markerBorderWidth, value); }

    [Display(GroupName = "距離マーカー", Name = "背景色")]
    [ColorPicker]
    public Color MarkerFillColor { get => _markerFillColor; set => Set(ref _markerFillColor, value); }

    [Display(GroupName = "距離マーカー", Name = "枠色")]
    [ColorPicker]
    public Color MarkerBorderColor { get => _markerBorderColor; set => Set(ref _markerBorderColor, value); }

    [Display(GroupName = "距離マーカー", Name = "文字色")]
    [ColorPicker]
    public Color MarkerTextColor { get => _markerTextColor; set => Set(ref _markerTextColor, value); }

    [Display(GroupName = "距離マーカー", Name = "フォント")]
    [FontComboBox]
    public string MarkerFontName { get => _markerFontName; set => Set(ref _markerFontName, value); }

    [Display(GroupName = "距離マーカー", Name = "文字サイズ")]
    [TextBoxSlider("F1", "px", 6.0, 40.0)]
    [Range(4.0, 100.0)]
    public double MarkerFontSize { get => _markerFontSize; set => Set(ref _markerFontSize, value); }

    public GpxMiniMapShapeParameter() : this(null) { }

    public GpxMiniMapShapeParameter(SharedDataStore? sharedData) : base(sharedData) { }

    public override IEnumerable<string> CreateMaskExoFilter(int keyFrameIndex, ExoOutputDescription desc, ShapeMaskExoOutputDescription shapeMaskDesc)
        => [];

    public override IEnumerable<string> CreateShapeItemExoFilter(int keyFrameIndex, ExoOutputDescription desc)
        => [];

    public override IShapeSource CreateShapeSource(IGraphicsDevicesAndContext devices)
        => new GpxMiniMapShapeSource(devices, this);

    protected override IEnumerable<IAnimatable> GetAnimatables() => [];

    protected override void LoadSharedData(SharedDataStore store)
    {
        var data = store.Load<SharedData>();
        if (data is null) return;
        data.CopyTo(this);
    }

    protected override void SaveSharedData(SharedDataStore store)
        => store.Save(new SharedData(this));

    private sealed class SharedData
    {
        public string GpxFilePath { get; set; } = string.Empty;
        public string StartTimeText { get; set; } = "0:00:00";
        public string EndTimeText { get; set; } = "1:00:00";
        public double StartDistanceKm { get; set; }
        public double MapWidth { get; set; } = 420.0;
        public double MapHeight { get; set; } = 420.0;
        public double Padding { get; set; } = 28.0;
        public double LineWidth { get; set; } = 8.0;
        public Color CourseColor { get; set; } = Color.FromRgb(0xFF, 0xD6, 0x00);
        public bool HighlightPassed { get; set; } = true;
        public Color PassedColor { get; set; } = Color.FromRgb(0x00, 0xE5, 0xFF);
        public double DotRadius { get; set; } = 11.0;
        public double DotBorderWidth { get; set; } = 3.0;
        public Color DotColor { get; set; } = Color.FromRgb(0xFF, 0x3B, 0x30);
        public Color DotBorderColor { get; set; } = Colors.White;
        public GpxMarkerInterval MarkerInterval { get; set; } = GpxMarkerInterval.Km1;
        public double MarkerRadius { get; set; } = 12.0;
        public double MarkerBorderWidth { get; set; } = 2.0;
        public Color MarkerFillColor { get; set; } = Colors.Black;
        public Color MarkerBorderColor { get; set; } = Colors.White;
        public Color MarkerTextColor { get; set; } = Colors.White;
        public string MarkerFontName { get; set; } = "Yu Gothic UI";
        public double MarkerFontSize { get; set; } = 13.0;
        public double MarkerTotalDistanceKm { get; set; }

        public SharedData() { }

        public SharedData(GpxMiniMapShapeParameter p)
        {
            GpxFilePath = p.GpxFilePath;
            StartTimeText = p.StartTimeText;
            EndTimeText = p.EndTimeText;
            StartDistanceKm = p.StartDistanceKm;
            MapWidth = p.MapWidth;
            MapHeight = p.MapHeight;
            Padding = p.Padding;
            LineWidth = p.LineWidth;
            CourseColor = p.CourseColor;
            HighlightPassed = p.HighlightPassed;
            PassedColor = p.PassedColor;
            DotRadius = p.DotRadius;
            DotBorderWidth = p.DotBorderWidth;
            DotColor = p.DotColor;
            DotBorderColor = p.DotBorderColor;
            MarkerInterval = p.MarkerInterval;
            MarkerRadius = p.MarkerRadius;
            MarkerBorderWidth = p.MarkerBorderWidth;
            MarkerFillColor = p.MarkerFillColor;
            MarkerBorderColor = p.MarkerBorderColor;
            MarkerTextColor = p.MarkerTextColor;
            MarkerFontName = p.MarkerFontName;
            MarkerFontSize = p.MarkerFontSize;
            MarkerTotalDistanceKm = p.MarkerTotalDistanceKm;
        }

        public void CopyTo(GpxMiniMapShapeParameter p)
        {
            p.GpxFilePath = GpxFilePath;
            p.StartTimeText = StartTimeText;
            p.EndTimeText = EndTimeText;
            p.StartDistanceKm = StartDistanceKm;
            p.MapWidth = MapWidth;
            p.MapHeight = MapHeight;
            p.Padding = Padding;
            p.LineWidth = LineWidth;
            p.CourseColor = CourseColor;
            p.HighlightPassed = HighlightPassed;
            p.PassedColor = PassedColor;
            p.DotRadius = DotRadius;
            p.DotBorderWidth = DotBorderWidth;
            p.DotColor = DotColor;
            p.DotBorderColor = DotBorderColor;
            p.MarkerInterval = MarkerInterval;
            p.MarkerRadius = MarkerRadius;
            p.MarkerBorderWidth = MarkerBorderWidth;
            p.MarkerFillColor = MarkerFillColor;
            p.MarkerBorderColor = MarkerBorderColor;
            p.MarkerTextColor = MarkerTextColor;
            p.MarkerFontName = MarkerFontName;
            p.MarkerFontSize = MarkerFontSize;
            p.MarkerTotalDistanceKm = MarkerTotalDistanceKm;
        }
    }
}