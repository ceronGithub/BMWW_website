// FILE    : Dashboard/FocusMode.cs
// PURPOSE : FOCUS-01. Kapag may bagong ongoing measurement (BMWW o CLO1A), lilipat ang Dashboard sa bookmark na napili sa Settings > Focus.
// DEPENDS : MainWindow (Bookmarks.cs: SwitchBookmark, _bms), Clo1aLotPage.OngoingKeys, DashSettings.Focus
// VERSION : v1 | 2026-12-11 | bago (FOCUS-01)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Dashboard;

/// <summary>
/// Settings > About and Paths > Focus: Off / Focus only on BMWW / Focus only on CLO1A.
/// Lilipat lang kapag may BAGONG ongoing (hindi paulit-ulit), kaya puwede pa ring pumunta ang user sa ibang bookmark pagkatapos.
/// Ang BMWW ongoing ay galing sa HandleOngoing (MainWindow.xaml.cs). Ang CLO1A ongoing ay tinitingnan dito kada 15 segundo sa lokal na kopya
/// ng CLO1A_server_reader (background thread), kahit hindi nakabukas ang CLO1A view. Kapag Off, walang binabasa.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _focusTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private HashSet<string> _c1Ongoing = new();     // mga CLO1A lot na ONGOING sa huling tingin
    private bool _focusBusy;

    private void InitFocusMode()
    {
        _focusTimer.Tick += async (_, _) => await CheckClo1aOngoingAsync();
        _focusTimer.Start();
    }

    /// <summary>Tawagin pagkatapos ma-save ang Settings: simulan ulit ang bilang, at kung may ongoing na sa BMWW, lumipat agad.</summary>
    private void OnFocusSettingChanged()
    {
        _c1Ongoing = new HashSet<string>();
        if (_settings.Focus != "Off" && _ongoingSet.Count > 0) _ = ApplyFocusAsync();
    }

    private async Task CheckClo1aOngoingAsync()
    {
        if (_settings.Focus == "Off") { _c1Ongoing = new HashSet<string>(); return; }
        if (_focusBusy) return;
        _focusBusy = true;
        try
        {
            var keys = await Task.Run(Clo1aLotPage.OngoingKeys);
            bool started = keys.Any(k => !_c1Ongoing.Contains(k));
            _c1Ongoing = keys;
            if (started) await ApplyFocusAsync();
        }
        catch (Exception ex) { DashLog.Error("Focus mode (CLO1A ongoing)", ex); }
        finally { _focusBusy = false; }
    }

    /// <summary>Lumipat sa napiling bookmark (hindi bubuksan ang rail). Kapag nasa napili na, walang gagalawin.</summary>
    private async Task ApplyFocusAsync()
    {
        try
        {
            var focus = _settings.Focus;
            if (focus == "Off") return;
            var target = focus == "CLO1A" ? _bms.FirstOrDefault(b => b.Name == "CLO1A") : _bmBmww;
            if (target == null) return;

            if (!_settings.NoPopup && WindowState == WindowState.Minimized) WindowState = WindowState.Normal;     // NOPOPUP-01
            if (!ReferenceEquals(_activeBm, target))
            {
                await SwitchBookmark(target, openRail: false);
                target.Tab.IsChecked = true;            // Sheet 4 #3: pati ang highlight ng bookmark tab ay sumusunod
                if (focus == "CLO1A" && FindClo1aNav(target.PanelHost, "dash") is { } dash) dash.IsChecked = true;      // sa Dashboard item
            }
            if (!_settings.NoPopup) Activate();                 // NOPOPUP-01: walang agaw ng focus
        }
        catch (Exception ex) { DashLog.Error("Focus mode (switch)", ex); }
    }

    private static RadioButton? FindClo1aNav(DependencyObject root, string tag)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is RadioButton rb && rb.GroupName == "Clo1aNav" && Equals(rb.Tag, tag)) return rb;
            var found = FindClo1aNav(child, tag);
            if (found != null) return found;
        }
        return null;
    }
}
