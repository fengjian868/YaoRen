using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Shared;
using YaoRen.Plugin.Services;

namespace YaoRen.Plugin.Views;

/// <summary>
/// 悬浮快速抽取球：点击抽一人，拖动换位置（位置自动记忆），拖动不误触。
/// 拖动采用 SecRandom FloatingWindow 同款方案：
/// - 处理器以 handledEventsToo 挂在窗口上（Avalonia Button 会把按下事件标记为已处理，
///   直接挂在按钮上的 XAML 处理器收不到，这是此前拖不动的根因）；
/// - 位置更新用「按下时屏幕锚点 + 指针屏幕位移」的绝对锚定公式，无反馈回环；
/// - Windows 上不用 BeginMoveDrag（原生移动循环会吞掉后续 Click，SecRandom 仅在
///   Linux/macOS 上走原生路径）。
/// </summary>
public partial class QuickPickWindow : Window
{
    private const double DragThreshold = 6;

    private readonly Plugin _plugin;
    private PixelPoint _startScreenPoint;
    private PixelPoint _startWindowPos;
    private bool _dragging;
    private bool _suppressClick;

    public QuickPickWindow(Plugin plugin)
    {
        InitializeComponent();
        _plugin = plugin;

        // 关键：handledEventsToo=true，否则 Button 内部把 PointerPressed/Released 标记为已处理后收不到
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);

        ApplyAppearance();
        UpdateTooltip();
        _plugin.Settings.PropertyChanged += OnSettingsChanged;
        if (_plugin.Rosters != null) _plugin.Rosters.ActiveRosterChanged += UpdateTooltip;

        // 关机/关闭时保存位置（OnClosed 时原生窗口已销毁，Position 会读回 (0,0) 覆盖正确值）
        Closing += (_, _) => SavePosition();
    }

    private RosterService? Rosters => IAppHost.TryGetService<RosterService>();

    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Models.Settings.QuickPickSize)
            or nameof(Models.Settings.QuickPickShape)
            or nameof(Models.Settings.QuickPickDraggable)
            or nameof(Models.Settings.QuickPickColor)
            or nameof(Models.Settings.ActiveRosterId))
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (e.PropertyName is not nameof(Models.Settings.ActiveRosterId))
                {
                    ApplyAppearance();
                }
                UpdateTooltip();
            });
        }
    }

    /// <summary>按设置应用悬浮按钮的大小、外形、颜色与文字。</summary>
    private void ApplyAppearance()
    {
        var size = Math.Clamp(_plugin.Settings.QuickPickSize, 40, 128);
        var color = Color.TryParse(_plugin.Settings.QuickPickColor, out var c)
            ? c
            : Color.Parse("#E86C5CE7");

        if (_plugin.Settings.QuickPickShape == Models.QuickPickShape.Pill)
        {
            // 胶囊：图标 + 文字（参考图样式），旁边配一个重置本轮小按钮
            var h = Math.Clamp((int)(size * 0.62), 34, 64);
            PickButton.Width = double.NaN;
            PickButton.Height = h;
            PickButton.Padding = new Thickness(Math.Max(14, h * 0.35), 0);
            PickButton.CornerRadius = new CornerRadius(h / 2);
            PickButton.FontSize = Math.Max(14, h * 0.44);
            BallContent.IsVisible = false;
            PillContent.IsVisible = true;
            ResetButton.IsVisible = true;
            ResetButton.Width = h;
            ResetButton.Height = h;
            ResetButton.Padding = new Thickness(0);
            ResetButton.CornerRadius = new CornerRadius(10);
            ResetIcon.FontSize = Math.Max(14, h * 0.46);
            ResetButton.Background = new SolidColorBrush(color);
        }
        else
        {
            // 圆球 / 方框：单一「抽」字按钮
            PickButton.Width = size;
            PickButton.Height = size;
            PickButton.Padding = new Thickness(0);
            PickButton.FontSize = Math.Max(16, size * 0.42);
            PickButton.CornerRadius = _plugin.Settings.QuickPickShape == Models.QuickPickShape.Ball
                ? new CornerRadius(size / 2)
                : new CornerRadius(14);
            BallContent.IsVisible = true;
            PillContent.IsVisible = false;
            ResetButton.IsVisible = false;
        }

        PickButton.Background = new SolidColorBrush(color);
    }

    public void RestorePosition()
    {
        var settings = _plugin.Settings;
        if (settings.QuickPickX >= 0 && settings.QuickPickY >= 0)
        {
            Position = new PixelPoint((int)settings.QuickPickX, (int)settings.QuickPickY);
            return;
        }

        var screens = Screens.All;
        if (screens.Count > 0)
        {
            var area = screens[0].WorkingArea;
            Position = new PixelPoint(area.X + area.Width - 120, area.Y + (int)(area.Height * 0.25));
        }
    }

    /// <summary>Show 之后再次定位：Windows 上 Show 前设置的 Position 会被系统落位覆盖。</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        RestorePosition();
    }

    private void SavePosition()
    {
        try
        {
            _plugin.Settings.QuickPickX = Position.X;
            _plugin.Settings.QuickPickY = Position.Y;
        }
        catch
        {
            // 窗口状态不可用时跳过
        }
    }

    private void UpdateTooltip()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var rosterName = _plugin.Settings.RosterNames.GetValueOrDefault(_plugin.Settings.ActiveRosterId, "未设置名单");
                ToolTip.SetTip(this, $"摇人器 · 当前名单：{rosterName}\n点击抽人，拖动移动位置");
            }
            catch
            {
                // 忽略
            }
        });
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _suppressClick = false;
        _dragging = _plugin.Settings.QuickPickDraggable;
        _startWindowPos = Position;
        // 屏幕空间锚点 = 窗口位置 + 指针相对窗口的 DIP 坐标 × DPI
        _startScreenPoint = Position + ToPixel(e.GetPosition(this));

        if (_dragging)
        {
            e.Pointer.Capture(this);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // SecRandom 同款绝对锚定公式：目标位置只由「按下窗口位置 + 指针屏幕位移」决定，
        // 与当前窗口位置无关，窗口被移动后坐标变化不会形成反馈回环
        var currentScreenPoint = Position + ToPixel(e.GetPosition(this));
        var delta = currentScreenPoint - _startScreenPoint;
        if (Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) > DragThreshold)
        {
            _suppressClick = true;
        }

        Position = _startWindowPos + delta;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        e.Pointer.Capture(null);

        // 拖完立即保存
        SavePosition();
    }

    private PixelPoint ToPixel(Point dip)
    {
        var scaling = RenderScaling;
        return new PixelPoint((int)Math.Round(dip.X * scaling), (int)Math.Round(dip.Y * scaling));
    }

    private void OnPickClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_suppressClick)
        {
            _suppressClick = false;
            return;
        }
        _plugin.QuickPick();
    }

    private void OnResetClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _plugin.ResetRound();
    }
}
