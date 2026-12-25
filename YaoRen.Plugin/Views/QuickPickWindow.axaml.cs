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
    private Point _lastPointerScreen;
    private bool _dragging;
    private bool _suppressClick;

    public QuickPickWindow(Plugin plugin)
    {
        InitializeComponent();
        _plugin = plugin;

        UpdateTooltip();
        _plugin.Settings.PropertyChanged += (_, _) => UpdateTooltip();
        if (_plugin.Rosters != null) _plugin.Rosters.ActiveRosterChanged += UpdateTooltip;
    }

    private RosterService? Rosters => IAppHost.TryGetService<RosterService>();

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
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _lastPointerScreen = e.GetPosition(null);
            _dragging = true;
            _suppressClick = false;
            e.Pointer.Capture(PickButton);
        }
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragging || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var current = e.GetPosition(null);
        var dx = current.X - _lastPointerScreen.X;
        var dy = current.Y - _lastPointerScreen.Y;
        if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5)
        {
            return;
        }

        if (Math.Abs(dx) > DragThreshold || Math.Abs(dy) > DragThreshold)
        {
            _suppressClick = true;
        }

        Position = new PixelPoint(Position.X + (int)dx, Position.Y + (int)dy);
        _lastPointerScreen = current;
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
