using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Shared;
using YaoRen.Plugin.Services;

namespace YaoRen.Plugin.Views;

/// <summary>
/// 悬浮快速抽取球：点击摇一人，拖动换位置（位置自动记忆），拖动不误触。
/// </summary>
public partial class QuickPickWindow : Window
{
    private const double DragThreshold = 6;

    private readonly Plugin _plugin;
    private Point _startPointer;
    private PixelPoint _startWindowPos;
    private bool _dragging;
    private bool _suppressClick;

    public QuickPickWindow(Plugin plugin)
    {
        InitializeComponent();
        _plugin = plugin;

        ApplyAppearance();
        UpdateTooltip();
        _plugin.Settings.PropertyChanged += OnSettingsChanged;
        if (_plugin.Rosters != null) _plugin.Rosters.ActiveRosterChanged += UpdateTooltip;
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

    /// <summary>按设置应用悬浮球的大小、外形、颜色与文字。</summary>
    private void ApplyAppearance()
    {
        var size = Math.Clamp(_plugin.Settings.QuickPickSize, 40, 128);
        Width = size + 12;
        Height = size + 12;
        PickButton.Width = size;
        PickButton.Height = size;
        PickButton.FontSize = Math.Max(16, size * 0.42);
        PickButton.CornerRadius = _plugin.Settings.QuickPickShape == Models.QuickPickShape.Ball
            ? new CornerRadius(size / 2)
            : new CornerRadius(14);
        if (Color.TryParse(_plugin.Settings.QuickPickColor, out var color))
        {
            PickButton.Background = new SolidColorBrush(color);
        }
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

    private void UpdateTooltip()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var rosterName = _plugin.Settings.RosterNames.GetValueOrDefault(_plugin.Settings.ActiveRosterId, "未设置名单");
                ToolTip.SetTip(this, $"摇人器 · 当前名单：{rosterName}\n点击摇人，拖动移动位置");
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

        _dragging = _plugin.Settings.QuickPickDraggable;
        _suppressClick = false;
        _startPointer = e.GetPosition(this);
        _startWindowPos = Position;
        if (_dragging)
        {
            e.Pointer.Capture(PickButton);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || !_plugin.Settings.QuickPickDraggable ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // 指针相对窗口的位移即为屏幕位移（窗口移动会被一起算入），直接叠加到当前窗口位置
        var current = e.GetPosition(this);
        var dxDip = current.X - _startPointer.X;
        var dyDip = current.Y - _startPointer.Y;
        if (Math.Max(Math.Abs(dxDip), Math.Abs(dyDip)) * RenderScaling > DragThreshold)
        {
            _suppressClick = true;
        }

        var dx = (int)Math.Round(dxDip * RenderScaling);
        var dy = (int)Math.Round(dyDip * RenderScaling);
        Position = new PixelPoint(Position.X + dx, Position.Y + dy);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        e.Pointer.Capture(null);

        // 保存位置
        _plugin.Settings.QuickPickX = Position.X;
        _plugin.Settings.QuickPickY = Position.Y;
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

    protected override void OnClosed(EventArgs e)
    {
        try
        {
            _plugin.Settings.QuickPickX = Position.X;
            _plugin.Settings.QuickPickY = Position.Y;
        }
        catch
        {
            // 忽略
        }
        base.OnClosed(e);
    }
}
