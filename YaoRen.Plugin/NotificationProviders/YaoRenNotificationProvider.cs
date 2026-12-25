using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Notification;

namespace YaoRen.Plugin.NotificationProviders;

/// <summary>
/// 摇人器结果提醒提供方：抽中后通过 ClassIsland 提醒（遮罩）展示结果。
/// </summary>
[NotificationProviderInfo(
    "F3C2A9D1-6B4E-4E7A-9C3B-A0E7C0FFEE01",
    "摇人器",
    "\uE77B",
    "展示摇人器的随机抽人结果")]
public class YaoRenNotificationProvider : NotificationProviderBase
{
    public NotificationRequest? Request { get; set; }

    /// <summary>
    /// 展示抽人结果遮罩提醒。
    /// </summary>
    public async Task ShowPickResultAsync(string names, double seconds, CancellationToken token)
    {
        using var registration = token.Register(() => Request?.Cancel());

        Request = new NotificationRequest
        {
            MaskContent = NotificationContent.CreateTwoIconsMask(names, factory: x =>
            {
                x.Duration = TimeSpan.FromSeconds(seconds);
                x.IsSpeechEnabled = false;
            })
        };
        ShowNotification(Request);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), token);
        }
        catch
        {
            // 被新的抽取请求取消
        }
    }
}
