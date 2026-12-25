using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using YaoRen.Plugin.Models;

namespace YaoRen.Plugin.Views;

/// <summary>
/// 抽取结果窗口：先滚动名单制造气氛，然后定格在抽中结果上，停留一段时间后自动关闭。
/// </summary>
public partial class DrawWindow : Window
{
    private readonly string _finalNames;
    private readonly double _duration;
    private readonly CancellationToken _token;
    private readonly List<string> _rollPool;
    private readonly DispatcherTimer _timer = new();
    private double _interval = 42;

    public DrawWindow(string finalNames, double duration, CancellationToken token, List<string> rollPool)
    {
        InitializeComponent();
        _finalNames = finalNames;
        _duration = duration;
        _token = token;
        _rollPool = rollPool;

        RollText.Text = "...";

        token.Register(CloseSafe);

        _timer.Interval = TimeSpan.FromMilliseconds(_interval);
        _timer.Tick += OnRollTick;
        _timer.Start();
    }

    /// <summary>按窗口实际尺寸（含 DPI 换算）水平居中、垂直 35% 处显示。</summary>
    private void CenterOnScreen()
    {
        try
        {
            var screens = Screens.All;
            if (screens.Count == 0 || Bounds.Width <= 0)
            {
                return;
            }

            var area = screens[0].WorkingArea;
            var w = (int)(Bounds.Width * RenderScaling);
            var h = (int)(Bounds.Height * RenderScaling);
            Position = new PixelPoint(
                area.X + Math.Max(0, (area.Width - w) / 2),
                area.Y + Math.Max(0, (int)((area.Height - h) * 0.35)));
        }
        catch
        {
            // 屏幕信息不可用时跳过
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // 滚动文字长短变化导致窗口尺寸变化时保持居中
        PropertyChanged += (_, args) =>
        {
            if (args.Property?.Name == nameof(Bounds))
            {
                CenterOnScreen();
            }
        };
        CenterOnScreen();
    }

    private void OnRollTick(object? sender, EventArgs e)
    {
        // 逐步减速滚动，最后定格
        _interval *= 1.22;
        _timer.Interval = TimeSpan.FromMilliseconds(_interval);

        if (_interval < 340 && _rollPool.Count > 0)
        {
            RollText.Text = _rollPool[RandomNumberGenerator.GetInt32(0, _rollPool.Count)];
            return;
        }

        // 定格结果
        _timer.Stop();
        RollText.Text = _finalNames;
        RollText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x5C));

        // 停留后自动关闭
        _ = CloseAfterDelayAsync();
    }

    private async Task CloseAfterDelayAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Max(1.0, _duration)), _token);
        }
        catch
        {
            // 被取消
        }
        CloseSafe();
    }

    private void CloseSafe()
    {
        try
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (IsVisible)
                {
                    Close();
                }
            });
        }
        catch
        {
            // 窗口已关闭
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
