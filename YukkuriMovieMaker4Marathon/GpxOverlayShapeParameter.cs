using System.ComponentModel.DataAnnotations;
using System.Windows.Media;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;
using YukkuriMovieMaker.Settings;

namespace YukkuriMovieMaker4Marathon;

public enum GpxDisplayMode
{
    [Display(Name = "競技時間")]
    ElapsedTime,

    [Display(Name = "距離")]
    Distance,
}

public enum GpxTextAlign
{
    [Display(Name = "左揃え")]
    Left,

    [Display(Name = "中央揃え")]
    Center,

    [Display(Name = "右揃え")]
    Right,
}

public sealed class GpxOverlayShapeParameter : ShapeParameterBase
{
    private string _gpxFilePath = string.Empty;
    private GpxDisplayMode _displayMode = GpxDisplayMode.ElapsedTime;
    private string _startTimeText = "0:00:00";
    private string _endTimeText = "1:00:00";
    private double _startDistanceKm = 0.0;
    private int _distanceDecimals = 1;
    private string _distanceUnit = "Km";

    private string _fontName = "Yu Gothic UI";
    private Color _fontColor = Colors.White;
    private bool _isBold = true;
    private bool _isItalic;
    private bool _isUnderline;
    private bool _isStrikethrough;
    private GpxTextAlign _textAlign = GpxTextAlign.Right;
    private double _layoutWidth = 500.0;

    [Display(GroupName = "GPX・同期", Name = "GPXファイル")]
    [TextEditor(AcceptsReturn = false)]
    public string GpxFilePath { get => _gpxFilePath; set => Set(ref _gpxFilePath, value); }

    [Display(GroupName = "GPX・同期", Name = "表示モード")]
    [EnumComboBox]
    public GpxDisplayMode DisplayMode { get => _displayMode; set => Set(ref _displayMode, value); }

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

    [Display(GroupName = "距離表示", Name = "小数桁数")]
    [TextBoxSlider("F0", "桁", 0, 3)]
    [Range(0, 3)]
    public int DistanceDecimals { get => _distanceDecimals; set => Set(ref _distanceDecimals, value); }

    [Display(GroupName = "距離表示", Name = "単位")]
    [TextEditor(AcceptsReturn = false)]
    public string DistanceUnit { get => _distanceUnit; set => Set(ref _distanceUnit, value); }

    [Display(GroupName = "テキスト", Name = "フォント")]
    [FontComboBox]
    public string FontName { get => _fontName; set => Set(ref _fontName, value); }

    [Display(GroupName = "テキスト", Name = "サイズ")]
    [AnimationSlider("F1", "px", 10.0, 300.0)]
    public Animation FontSize { get; } = new(96.0, 1.0, 1000.0);

    [Display(GroupName = "テキスト", Name = "文字色")]
    [ColorPicker]
    public Color FontColor { get => _fontColor; set => Set(ref _fontColor, value); }

    [Display(GroupName = "テキスト", Name = "太字")]
    [ToggleSlider]
    public bool IsBold { get => _isBold; set => Set(ref _isBold, value); }

    [Display(GroupName = "テキスト", Name = "イタリック")]
    [ToggleSlider]
    public bool IsItalic { get => _isItalic; set => Set(ref _isItalic, value); }

    [Display(GroupName = "テキスト", Name = "下線")]
    [ToggleSlider]
    public bool IsUnderline { get => _isUnderline; set => Set(ref _isUnderline, value); }

    [Display(GroupName = "テキスト", Name = "打ち消し線")]
    [ToggleSlider]
    public bool IsStrikethrough { get => _isStrikethrough; set => Set(ref _isStrikethrough, value); }

    [Display(GroupName = "テキスト", Name = "文字揃え")]
    [EnumComboBox]
    public GpxTextAlign TextAlign { get => _textAlign; set => Set(ref _textAlign, value); }

    [Display(GroupName = "テキスト", Name = "配置幅")]
    [TextBoxSlider("F0", "px", 100.0, 1920.0)]
    [Range(50.0, 4096.0)]
    public double LayoutWidth { get => _layoutWidth; set => Set(ref _layoutWidth, value); }

    public GpxOverlayShapeParameter() : this(null) { }

    public GpxOverlayShapeParameter(SharedDataStore? sharedData) : base(sharedData) { }

    public override IEnumerable<string> CreateMaskExoFilter(int keyFrameIndex, ExoOutputDescription desc, ShapeMaskExoOutputDescription shapeMaskDesc)
        => [];

    public override IEnumerable<string> CreateShapeItemExoFilter(int keyFrameIndex, ExoOutputDescription desc)
        => [];

    public override IShapeSource CreateShapeSource(IGraphicsDevicesAndContext devices)
        => new GpxOverlayShapeSource(devices, this);

    protected override IEnumerable<IAnimatable> GetAnimatables()
        => [FontSize];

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
        public GpxDisplayMode DisplayMode { get; set; }
        public string StartTimeText { get; set; } = "0:00:00";
        public string EndTimeText { get; set; } = "1:00:00";
        public double StartDistanceKm { get; set; }
        public int DistanceDecimals { get; set; } = 1;
        public string DistanceUnit { get; set; } = "Km";
        public string FontName { get; set; } = "Yu Gothic UI";
        public Animation FontSize { get; set; } = new(96.0, 1.0, 1000.0);
        public Color FontColor { get; set; } = Colors.White;
        public bool IsBold { get; set; } = true;
        public bool IsItalic { get; set; }
        public bool IsUnderline { get; set; }
        public bool IsStrikethrough { get; set; }
        public GpxTextAlign TextAlign { get; set; } = GpxTextAlign.Right;
        public double LayoutWidth { get; set; } = 500.0;

        public SharedData() { }

        public SharedData(GpxOverlayShapeParameter p)
        {
            GpxFilePath = p.GpxFilePath;
            DisplayMode = p.DisplayMode;
            StartTimeText = p.StartTimeText;
            EndTimeText = p.EndTimeText;
            StartDistanceKm = p.StartDistanceKm;
            DistanceDecimals = p.DistanceDecimals;
            DistanceUnit = p.DistanceUnit;
            FontName = p.FontName;
            FontSize.CopyFrom(p.FontSize);
            FontColor = p.FontColor;
            IsBold = p.IsBold;
            IsItalic = p.IsItalic;
            IsUnderline = p.IsUnderline;
            IsStrikethrough = p.IsStrikethrough;
            TextAlign = p.TextAlign;
            LayoutWidth = p.LayoutWidth;
        }

        public void CopyTo(GpxOverlayShapeParameter p)
        {
            p.GpxFilePath = GpxFilePath;
            p.DisplayMode = DisplayMode;
            p.StartTimeText = StartTimeText;
            p.EndTimeText = EndTimeText;
            p.StartDistanceKm = StartDistanceKm;
            p.DistanceDecimals = DistanceDecimals;
            p.DistanceUnit = DistanceUnit;
            p.FontName = FontName;
            p.FontSize.CopyFrom(FontSize);
            p.FontColor = FontColor;
            p.IsBold = IsBold;
            p.IsItalic = IsItalic;
            p.IsUnderline = IsUnderline;
            p.IsStrikethrough = IsStrikethrough;
            p.TextAlign = TextAlign;
            p.LayoutWidth = LayoutWidth;
        }
    }
}