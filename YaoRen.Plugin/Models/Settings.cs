using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace YaoRen.Plugin.Models;

/// <summary>
/// 插件设置。所有常用设置项平铺在本类上，属性变更时由入口点自动保存。
/// 字典类设置（名单索引、科目绑定）在 UI 修改后需显式调用 <see cref="Plugin.SaveSettings"/>。
/// </summary>
public class Settings : INotifyPropertyChanged
{
    private Guid _activeRosterId;
    private Guid _defaultRosterId;
    private bool _enableLessonLinkage = true;
    private DrawMode _drawMode = DrawMode.WeightedFair;
    private GenderFilter _quickPickGender = GenderFilter.All;
    private int _quickPickCount = 1;
    private bool _avoidRecentPicks = true;
    private bool _breakTimeDisable = true;
    private bool _showNotification = true;
    private bool _showResultWindow = true;
    private double _resultWindowDuration = 6.0;
    private bool _speechEnabled;
    private string _speechBeforeText = "";
    private string _speechAfterText = "请回答问题";
    private bool _showQuickPick;
    private double _quickPickX = -1;
    private double _quickPickY = -1;
    private double _quickPickSize = 80;
    private bool _quickPickDraggable = true;
    private QuickPickShape _quickPickShape = QuickPickShape.Full;
    private string _quickPickColor = "#E86C5CE7";
    private bool _quickPickMiniLiquidGlass = true;
    private int _historyRetentionDays = 60;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    // ---------- 名单 ----------

    /// <summary>名单索引：rosterId -> 显示名。名单内容保存在 Rosters/{id}.json。</summary>
    public Dictionary<Guid, string> RosterNames { get; set; } = new();

    public Guid ActiveRosterId
    {
        get => _activeRosterId;
        set => SetField(ref _activeRosterId, value);
    }

    /// <summary>默认名单：无科目绑定命中时回退到这份名单。</summary>
    public Guid DefaultRosterId
    {
        get => _defaultRosterId;
        set => SetField(ref _defaultRosterId, value);
    }

    /// <summary>科目绑定：subjectId -> rosterId。</summary>
    public Dictionary<Guid, Guid> SubjectRosterMap { get; set; } = new();

    /// <summary>启用课程联动：上课时按当前科目自动切换名单。</summary>
    public bool EnableLessonLinkage
    {
        get => _enableLessonLinkage;
        set => SetField(ref _enableLessonLinkage, value);
    }

    /// <summary>悬浮摇人球大小（像素，40~128）。</summary>
    public double QuickPickSize
    {
        get => _quickPickSize;
        set => SetField(ref _quickPickSize, Math.Clamp(value, 40, 128));
    }

    /// <summary>悬浮摇人球是否可以拖动换位置。</summary>
    public bool QuickPickDraggable
    {
        get => _quickPickDraggable;
        set => SetField(ref _quickPickDraggable, value);
    }

    /// <summary>悬浮摇人球外形：圆球 / 方框。</summary>
    public QuickPickShape QuickPickShape
    {
        get => _quickPickShape;
        set => SetField(ref _quickPickShape, value);
    }

    /// <summary>悬浮摇人球颜色（#AARRGGBB）。</summary>
    public string QuickPickColor
    {
        get => _quickPickColor;
        set => SetField(ref _quickPickColor, string.IsNullOrWhiteSpace(value) ? "#E86C5CE7" : value.Trim());
    }

    /// <summary>Mini 布局使用 LiquidGlass（毛玻璃）效果；仅 Mini 布局生效。</summary>
    public bool QuickPickMiniLiquidGlass
    {
        get => _quickPickMiniLiquidGlass;
        set => SetField(ref _quickPickMiniLiquidGlass, value);
    }

    // ---------- 抽取 ----------

    public DrawMode DrawMode
    {
        get => _drawMode;
        set => SetField(ref _drawMode, value);
    }

    /// <summary>快捷抽取（悬浮窗 / URI 不带参数时）的抽取人数。</summary>
    public int QuickPickCount
    {
        get => _quickPickCount;
        set => SetField(ref _quickPickCount, Math.Clamp(value, 1, 10));
    }

    public GenderFilter QuickPickGender
    {
        get => _quickPickGender;
        set => SetField(ref _quickPickGender, value);
    }

    /// <summary>启用最近抽中降权，避免同一个人被连续抽到。</summary>
    public bool AvoidRecentPicks
    {
        get => _avoidRecentPicks;
        set => SetField(ref _avoidRecentPicks, value);
    }

    /// <summary>课间（非上课时间）自动禁用抽取，防止误触发。</summary>
    public bool BreakTimeDisable
    {
        get => _breakTimeDisable;
        set => SetField(ref _breakTimeDisable, value);
    }

    // ---------- 展示 ----------

    public bool ShowNotification
    {
        get => _showNotification;
        set => SetField(ref _showNotification, value);
    }

    public bool ShowResultWindow
    {
        get => _showResultWindow;
        set => SetField(ref _showResultWindow, value);
    }

    /// <summary>结果窗口停留秒数。</summary>
    public double ResultWindowDuration
    {
        get => _resultWindowDuration;
        set => SetField(ref _resultWindowDuration, Math.Clamp(value, 1.5, 60));
    }

    public bool SpeechEnabled
    {
        get => _speechEnabled;
        set => SetField(ref _speechEnabled, value);
    }

    public string SpeechBeforeText
    {
        get => _speechBeforeText;
        set => SetField(ref _speechBeforeText, value);
    }

    public string SpeechAfterText
    {
        get => _speechAfterText;
        set => SetField(ref _speechAfterText, value);
    }

    // ---------- 悬浮窗 ----------

    public bool ShowQuickPick
    {
        get => _showQuickPick;
        set => SetField(ref _showQuickPick, value);
    }

    /// <summary>悬浮窗位置（-1 表示使用默认位置）。</summary>
    public double QuickPickX
    {
        get => _quickPickX;
        set => SetField(ref _quickPickX, value);
    }

    public double QuickPickY
    {
        get => _quickPickY;
        set => SetField(ref _quickPickY, value);
    }

    // ---------- 历史 ----------

    public int HistoryRetentionDays
    {
        get => _historyRetentionDays;
        set => SetField(ref _historyRetentionDays, Math.Clamp(value, 7, 3650));
    }
}
