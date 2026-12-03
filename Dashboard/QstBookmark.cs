using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Dashboard;

/// <summary>
/// QST bookmark: nasa ilalim ng BMWW, may sariling slide-out panel at sariling view (QstView).
/// Pindot sa QST = lilipat sa QST view; pindot ulit = bukas / sara ang panel. Pindot sa BMWW = balik sa dashboard.
/// </summary>
public partial class MainWindow
{
    private bool _qstActive;

    private void InitQst()
    {
        // ilagay ang QST sa ilalim ng BMWW kahit magbago ang laki ng BMWW tab
        BookmarkBmww.SizeChanged += (_, _) =>
            BookmarkQst.Margin = new Thickness(0, BookmarkBmww.Margin.Top + BookmarkBmww.ActualHeight + 8, 0, 0);
    }

    private async void Qst_Click(object sender, RoutedEventArgs e)
    {
        if (!_qstActive) await SwitchBookmark(true);
        else await SetRail(!_railOpen);
    }

    /// <summary>Lumipat sa pagitan ng BMWW (dashboard) at QST. Kung bukas ang rail, magpapalit ng panel; kung sarado, bubuksan.</summary>
    private async Task SwitchBookmark(bool qst)
    {
        if (_qstActive == qst) return;

        var oldHost = qst ? RailPanelHost : QstPanelHost;
        var newHost = qst ? QstPanelHost : RailPanelHost;
        var oldShift = qst ? RailPanelShift : QstPanelShift;
        var newShift = qst ? QstPanelShift : RailPanelShift;

        _qstActive = qst;
        QstView.Visibility = qst ? Visibility.Visible : Visibility.Collapsed;
        ContentGrid.Visibility = qst ? Visibility.Collapsed : Visibility.Visible;

        if (_railOpen)
        {
            var dur = TimeSpan.FromMilliseconds(300);
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            oldHost.IsHitTestVisible = false;
            newHost.IsHitTestVisible = true;
            oldShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-RailWidth, dur) { EasingFunction = ease });
            newShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, dur) { EasingFunction = ease });
        }
        else
        {
            await SetRail(true);
        }

        if (!qst) await RefreshAsync(false);                           // balik sa dashboard: i-update ang laman
    }
}
