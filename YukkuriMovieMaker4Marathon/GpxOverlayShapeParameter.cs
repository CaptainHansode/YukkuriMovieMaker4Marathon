using System.ComponentModel.DataAnnotations;
using System.Windows.Media;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Exo;
using YukkuriMovieMaker.Player.Video;
using YukkuriMovieMaker.Plugin.Shape;
using YukkuriMovieMaker.Project;

namespace YukkuriMovieMaker4Marathon;

public enum GpxDisplayMode
{
    [Display(Name = "競技時間")]
    ElapsedTime,

    [Display(Name = "距離")]
    Distance,

    [Display(Name = "実時刻")]
    RealTime,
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

public enum GpxTextDecoration
{
    [Display(Name = "なし")]
    None,

    [Display(Name = "影")]
    Shadow,

    [Display(Name = "影（薄）")]
    ShadowLight,

    [Display(Name = "丸縁取り")]
    RoundBorder,

    [Display(Name = "丸縁取り（薄）")]
    RoundBorderLight,

    [Display(Name = "角縁取り")]
    SquareBorder,

    [Display(Name = "角縁取り（薄）")]
    SquareBorderLight,
}

public sealed class GpxOverlayShapeParameter : ShapeParameterBase
{
    private string _gpxFilePath = string.Empty;
    private GpxDisplayMode _displayMode = GpxDisplayMode.ElapsedTime;
    private string _startTimeText = "0:00:00";
    private string _endTimeText = "1:00:00";
    private double _startDistanceKm = 0.0;
    private bool _useGpxStartDistance = false;
    private string _realTimeFormat = "HH:mm:ss";
    private int _distanceDecimals = 1;
    private string _distanceUnit = "Km";

    private string _fontName = "Yu Gothic UI";
    private Color _fontColor = Colors.White;
    private GpxTextDecoration _textDecoration = GpxTextDecoration.None;
    private Color _decorationColor = Colors.Black;
    private double _decorationWidth = 6.0;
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

    [Display(GroupName = "GPX・同期", Name = "GPXより取得する", Description = "オンの場合、開始距離の値を無視して計測時間に対応するGPXの累積距離を自動表示します")]
    [ToggleSlider]
    public bool UseGpxStartDistance { get => _useGpxStartDistance; set => Set(ref _useGpxStartDistance, value); }

    [Display(GroupName = "時刻表示", Name = "実時刻フォーマット", Description = "例: HH:mm:ss / H:mm:ss / HH:mm")]
    [TextEditor(AcceptsReturn = false)]
    public string RealTimeFormat { get => _realTimeFormat; set => Set(ref _realTimeFormat, value); }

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

    [Display(GroupName = "テキスト", Name = "装飾")]
    [EnumComboBox]
    public GpxTextDecoration TextDecoration { get => _textDecoration; set => Set(ref _textDecoration, value); }

    [Display(GroupName = "テキスト", Name = "装飾色")]
    [ColorPicker]
    public Color DecorationColor { get => _decorationColor; set => Set(ref _decorationColor, value); }

    [Display(GroupName = "テキスト", Name = "装飾の太さ", Description = "縁取りの太さ / 影のずれ幅")]
    [TextBoxSlider("F1", "px", 0.5, 20.0)]
    [Range(0.0, 50.0)]
    public double DecorationWidth { get => _decorationWidth; set => Set(ref _decorationWidth, value); }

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
        public string RealTimeFormat { get; set; } = "HH:mm:ss";
        public int DistanceDecimals { get; set; } = 1;
        public string DistanceUnit { get; set; } = "Km";
        public string FontName { get; set; } = "Yu Gothic UI";
        public Animation FontSize { get; set; } = new(96.0, 1.0, 1000.0);
        public Color FontColor { get; set; } = Colors.White;
        public GpxTextDecoration TextDecoration { get; set; }
        public Color DecorationColor { get; set; } = Colors.Black;
        public double DecorationWidth { get; set; } = 6.0;
        public bool IsBold { get; set; } = true;
        public bool IsItalic { get; set; }
        public bool IsUnderline { get; set; }
        public bool IsStrikethrough { get; set; }
        public GpxTextAlign TextAlign { get; set; } = GpxTextAlign.Right;
        public double LayoutWidth { get; set; } = 500.0;
        // プロパティ一覧
        public bool UseGpxStartDistance { get; set; }

        public SharedData() { }

        public SharedData(GpxOverlayShapeParameter p)
        {
            GpxFilePath = p.GpxFilePath;
            DisplayMode = p.DisplayMode;
            StartTimeText = p.StartTimeText;
            EndTimeText = p.EndTimeText;
            StartDistanceKm = p.StartDistanceKm;
            RealTimeFormat = p.RealTimeFormat;
            DistanceDecimals = p.DistanceDecimals;
            DistanceUnit = p.DistanceUnit;
            FontName = p.FontName;
            FontSize.CopyFrom(p.FontSize);
            FontColor = p.FontColor;
            TextDecoration = p.TextDecoration;
            DecorationColor = p.DecorationColor;
            DecorationWidth = p.DecorationWidth;
            IsBold = p.IsBold;
            IsItalic = p.IsItalic;
            IsUnderline = p.IsUnderline;
            IsStrikethrough = p.IsStrikethrough;
            TextAlign = p.TextAlign;
            LayoutWidth = p.LayoutWidth;
            UseGpxStartDistance = p.UseGpxStartDistance;
        }

        public void CopyTo(GpxOverlayShapeParameter p)
        {
            p.GpxFilePath = GpxFilePath;
            p.DisplayMode = DisplayMode;
            p.StartTimeText = StartTimeText;
            p.EndTimeText = EndTimeText;
            p.StartDistanceKm = StartDistanceKm;
            p.RealTimeFormat = RealTimeFormat;
            p.DistanceDecimals = DistanceDecimals;
            p.DistanceUnit = DistanceUnit;
            p.FontName = FontName;
            p.FontSize.CopyFrom(FontSize);
            p.FontColor = FontColor;
            p.TextDecoration = TextDecoration;
            p.DecorationColor = DecorationColor;
            p.DecorationWidth = DecorationWidth;
            p.IsBold = IsBold;
            p.IsItalic = IsItalic;
            p.IsUnderline = IsUnderline;
            p.IsStrikethrough = IsStrikethrough;
            p.TextAlign = TextAlign;
            p.LayoutWidth = LayoutWidth;
            p.UseGpxStartDistance = UseGpxStartDistance;
        }
    }
}