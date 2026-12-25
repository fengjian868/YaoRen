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

    public DrawWindow(string finalNames, string rosterName, double duration, CancellationToken token,
        string subInfo, List<string> rollPool)
    {
        InitializeComponent();
        _finalNames = finalNames;
        _duration = duration;
        _token = token;
        _rollPool = rollPool;

        TitleText.Text = $"来自名单「{rosterName}」";
        SubText.Text = subInfo;
        RollText.Text = "...";

        // 屏幕中央偏上显示
        var screens = Screens.All;
        if (screens.Count > 0)
        {
            var workArea = screens[0].WorkingArea;
            Position = new PixelPoint(
                (int)(workArea.X + (workArea.Width - 560) / 2),
                (int)(workArea.Y + workArea.Height * 0.32));
        }

        token.Register(CloseSafe);

        _timer.Interval = TimeSpan.FromMilliseconds(_interval);
        _timer.Tick += OnRollTick;
        _timer.Start();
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
