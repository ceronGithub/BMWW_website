using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Dashboard;

/// <summary>
/// Fading na dialog sa gitna ng board kung sino ang susunod na gagalaw (hal. WHITE PLAYER, X MOVE, PLAYER 2 GUESS).
/// Lumalabas sandali at kusang nawawala; hindi hinaharang ang click sa board.
/// </summary>
public sealed class TurnToast : Border
{
    private readonly TextBlock _text;

    public TurnToast()
    {
        IsHitTestVisible = false;
        Opacity = 0;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x1B, 0x22, 0x29));
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(28, 12, 28, 12);
        _text = new TextBlock { Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center };
        Child = _text;
    }

    /// <summary>Ipakita ang mensahe: mabilis na lilitaw, mananatili sandali, tapos mawawala.</summary>
    public void Show(string text)
    {
        _text.Text = text;
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(750))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1350))));
        BeginAnimation(OpacityProperty, fade);
    }
}
