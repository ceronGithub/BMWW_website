using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace BMWW;

/// <summary>Isang group o tag card sa screen.</summary>
public class LotCard
{
    public string Name { get; set; } = "";
    public string Header { get; set; } = "";
    public string Members { get; set; } = "";
}

/// <summary>
/// Lot Tracking tab (Sec 9). Tuloy-tuloy na binabantayan ang Data source 2 at 3 (kada 5 segundo, kahit nasa ibang tab);
/// ang rows, tags, notes at groups ay naka-save sa saving at server kaya nandoon pa rin pagbukas ulit ng app.
/// </summary>
public partial class LotView : UserControl
{
    private const string DragFormat = "LotIds";
    private const int MaxMembersShown = 40;

    private AppSettings _settings = new();
    private LotState _state = new();
    private bool _started;
    private bool _headless;                         // rescan_all.bat (--rescan): walang window; walang popup at walang timer
    private int _busy;                              // 1 = may tumatakbong refresh
    private bool _serverPending;                    // hindi umabot sa server ang huling save
    private bool _filePending;                      // may CSV / Excel na hindi naisulat (hal. nakabukas sa Excel)
    private DateTime _lastFileRetry = DateTime.MinValue;
    private DateTime _lastJsonCheck = DateTime.MinValue;   // huling tingin kung nabura ang lot_tracking.json (kada 30 segundo lang)
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private DispatcherTimer? _timer;
    private Point _dragStart;

    public bool IsBusy => _busy == 1;

    public LotView()
    {
        InitializeComponent();
        Loaded += (_, _) => { ButtonIcons.Apply(this); PageDepth.Apply(this); };       // S4-09 / S4-29: icon, smooth hover, lalim, fade-in
        TagBox.ItemsSource = LotConfig.Tags.Select(t => t.Length == 0 ? "(no tag / automatic)" : t).ToList();
        StatusBox.ItemsSource = new[] { "(automatic)", LotConfig.Ongoing, LotConfig.Done };
        StatusBox.SelectedIndex = 0;
        TagBox.SelectedIndex = 0;
        BarTypeBox.ItemsSource = new[] { "(auto from slider count)", "LB (90)", "MB (70)" };
        BarTypeBox.SelectedIndex = 0;
    }

    // ---------- simula / settings ----------

    /// <summary>Pagbukas ng app: basahin ang naka-save, ipakita, at simulan ang pagbabantay.</summary>
    public void Start(AppSettings s)
    {
        _settings = s;
        _state = LotTracker.Load(s);
        _started = true;
        RefreshTagBox();
        var tagsChanged = ApplyTagClear() | LotTracker.EnableBarcodeRule(_state, LotTracker.ResolveBarcodeRuleSince(s, _state));      // BARCODE-02 / 05: exempt ayon sa PETSA ng unang takbo (nasa Saving at Server din)
        Render();
        if (tagsChanged) _ = SaveAsync();

        _timer?.Stop();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
        _ = TickAsync();
    }

    /// <summary>
    /// rescan_all.bat (BMWW.exe --rescan): ang parehong RESCAN ALL ng button, pero walang window, walang timer at walang popup (ang barcode prompt ay hindi lalabas).
    /// Ibinabalik ang status text (nagsisimula sa "Rescan done" kapag natapos).
    /// </summary>
    public async Task<string> RescanHeadlessAsync(AppSettings s)
    {
        _headless = true;
        _settings = s;
        _state = LotTracker.Load(s);
        _started = true;
        RefreshTagBox();
        ApplyTagClear();
        LotTracker.EnableBarcodeRule(_state, LotTracker.ResolveBarcodeRuleSince(s, _state));
        await RescanAsync();
        return SaveStatus.Text;
    }

    /// <summary>Pagkatapos mag-save ng Settings (maaaring nagbago ang path).</summary>
    public void UpdateSettings(AppSettings s)
    {
        if (!_started) { Start(s); return; }
        _settings = s;
        _state = LotTracker.Load(s);
        RefreshTagBox();
        var tagsChanged = ApplyTagClear() | LotTracker.EnableBarcodeRule(_state, LotTracker.ResolveBarcodeRuleSince(s, _state));      // BARCODE-02 / 05: exempt ayon sa PETSA ng unang takbo (nasa Saving at Server din)
        Render();
        if (tagsChanged) _ = SaveAsync();
        _ = TickAsync();
    }

    /// <summary>T15: ang dropdown ng tag ay sumusunod sa Settings > Lot tags.</summary>
    private void RefreshTagBox()
    {
        TagBox.ItemsSource = LotConfig.Tags.Select(t => t.Length == 0 ? "(no tag / automatic)" : t).ToList();
        TagBox.SelectedIndex = 0;
    }

    /// <summary>T15 mode ALL: alisin sa mga lot ng PC na ito ang mga tag na tinanggal sa Settings (balik sa automatic). Isang beses lang; binubura ang listahan pagkatapos.</summary>
    private bool ApplyTagClear()
    {
        var list = (_settings.TagsToClear ?? "").Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (list.Length == 0) return false;
        var n = 0;
        foreach (var r in _state.Rows)
        {
            if (r.Tag.Length == 0 || !list.Contains(r.Tag, StringComparer.OrdinalIgnoreCase)) continue;
            r.Tag = "";
            r.TagManual = false;
            r.TagAuto = false;
            LotTracker.AutoTag(r);
            n++;
        }
        _settings.TagsToClear = "";
        try { SettingsService.Save(_settings); } catch { /* hindi hadlang; uulitin sa susunod na bukas */ }
        return n > 0;
    }

    /// <summary>Pagbukas ng tab.</summary>
    public void ShowTab()
    {
        if (_started) _ = TickAsync();
    }

    private async Task TickAsync()
    {
        try
        {
            if (_serverPending)
            {
                var s0 = _settings;
                await Task.Run(() => Mirror.Resync(s0, LotTracker.ImagesFolder));      // ikopya sa server ang mga larawang hindi nakarating
                await SaveAsync();
            }
            await RefreshAsync();
            // may file na hindi naisulat: ulitin kada 15 segundo (pagkatapos ng RefreshAsync, para nabasa muna ang manual na edit)
            if (_filePending && DateTime.Now - _lastFileRetry > TimeSpan.FromSeconds(15))
            {
                _lastFileRetry = DateTime.Now;
                await SaveAsync();
            }
            // nabura ang lot_tracking.json (Saving o Server)? gawin ulit mula sa laman ng memory; kapag meron na, normal na update lang
            if (!_serverPending && DateTime.Now - _lastJsonCheck > TimeSpan.FromSeconds(30))
            {
                _lastJsonCheck = DateTime.Now;
                var s1 = _settings;
                if (await Task.Run(() => LotTracker.JsonMissing(s1))) await SaveAsync();
            }
            await SyncGroupExcelAsync();
        }
        catch (Exception ex) { ErrorTrap.Log("Lot tracking", ex); }
    }

    /// <summary>
    /// S5-03c: group Excel (group_lot_monitoring) na hindi umuupdate pagkatapos mag-edit sa Dashboard (Per shift / group).
    /// (1) RENAME sa Dashboard (names.json) ay walang binabago sa lot row, kaya hindi na-save ang Excel: ngayon binabantayan ang names.json.
    /// (2) Kapag naka-lock ang Excel (nakabukas sa Excel), nabigo ang pagsulat at walang umuulit: ngayon inuulit hanggang maisulat.
    /// </summary>
    private async Task SyncGroupExcelAsync()
    {
        if (!_started) return;
        var s = _settings;
        bool renamed = await Task.Run(() => GroupLotMonitoringExport.NamesChanged(s));
        if (!renamed && !GroupLotMonitoringExport.Pending) return;

        await _saveGate.WaitAsync();
        try
        {
            if (!ReferenceEquals(s, _settings)) return;
            var rows = _state.Rows.ToList();
            await Task.Run(() => GroupLotMonitoringExport.Save(s, rows));
            // S5-03h: indication na na-update (o naghihintay) ang group Excel
            var time = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
            if (GroupLotMonitoringExport.Written.Length > 0)
                SaveStatus.Text = $"{GroupLotMonitoringExport.WrittenText()} ({time})";
            else if (GroupLotMonitoringExport.Pending)
                SaveStatus.Text = $"A group Excel is open in Excel or not reachable ({time}). It will be updated automatically when it is closed.";
        }
        catch (Exception ex) { ErrorTrap.Log("Group Excel sync", ex); }
        finally { _saveGate.Release(); }
    }

    // ---------- pagbabantay sa Data source 2 at 3 ----------

    private async Task RefreshAsync()
    {
        if (!_started || Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var s = _settings;
            var ds2 = (s.DataSource2 ?? "").Trim();
            var ds3 = (s.DataSource3 ?? "").Trim();
            var ds4 = (s.DataSource4 ?? "").Trim();

            // mga row na hindi pa DONE at may _Time file: kailangan ding basahin ang END TIME
            var pending = _state.Rows
                .Where(r => r.Status != LotConfig.Done && !string.IsNullOrEmpty(r.TimePath))
                .Select(r => (r.Id, r.TimePath, r.DataPath, r.Start)).ToList();

            // mga ONGOING na row: binabasa ang oras ng DATA file at slider count habang tumatakbo ("updating" at progress sa Dashboard)
            var live = _state.Rows
                .Where(r => r.Status == LotConfig.Ongoing && r.DataPath.Length > 0)
                .Select(r => (r.Id, r.DataPath)).ToList();

            var scan = await Task.Run(() =>
            {
                RecipeReader.Refresh(s);                                   // Sheet5: recipe ng machine (Data source 5, Current.ini)
                var list = LotScanner.Scan(ds2, LotConfig.Ds2, out var ok2);
                list.AddRange(LotScanner.Scan(ds3, LotConfig.Ds3, out var ok3));

                var ends = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                // Sheet 3 (C673, B512): END TIME mula sa DATA file (o _Time file, inaayos ang maling petsa); kapag kasusulat pa lang ng machine ang DATA file,
                // hindi pa tapos ang measurement, kaya hindi muna binibilang ang END TIME (dati nagiging DONE agad habang ongoing pa).
                foreach (var e in list)
                {
                    if (LotScanner.RecentlyWritten(e.DataPath)) continue;
                    var end = LotScanner.ReadEndBest(e.TimePath, e.DataPath, e.Start);
                    if (end.HasValue) ends[e.Source + "|" + e.Key] = end.Value;
                }
                foreach (var p in pending)
                {
                    if (ends.ContainsKey(p.Id) || LotScanner.RecentlyWritten(p.DataPath)) continue;
                    var end = LotScanner.ReadEndBest(p.TimePath, p.DataPath, p.Start);
                    if (end.HasValue) ends[p.Id] = end.Value;
                }
                var liveInfo = live.Select(l => (l.Id, Time: LotScanner.FileTime(l.DataPath), Sl: LotScanner.ReadSliderCount(l.DataPath))).ToList();
                var groupOver = LotTracker.ReadGroupOverrides(s);          // manual na group galing sa Dashboard (null = hindi maabot)
                var rowEdits = LotTracker.ReadRowEdits(s);                 // S4-16: Operator / Bar type / Tag galing sa Dashboard (null = hindi maabot)
                var shiftOps = LotTracker.ReadShiftOperators(s);
                var fileEdits = LotFileSync.ReadChanges();                  // manual na edit sa Excel / CSV (Operator, Bar type, Remarks, Tag, Status)
                var units = MasterUnitMark.Load(ds4);                      // Master Unit (Data source 4) para sa PASS / FAIL
                var standard = MasterUnitProcessor.LoadData(s);            // standard reading = CL
                return (list, ok2, ok3, ends, liveInfo, groupOver, rowEdits, shiftOps, fileEdits, units, standard);
            });

            if (!ReferenceEquals(s, _settings)) return;         // nagbago ang settings habang nagbabasa

            bool changed = LotTracker.Merge(_state, scan.list, scan.ok2, scan.ok3, scan.ends);
            changed |= LotTracker.ApplyBarcodeExempt(_state);               // BARCODE-05 (#2, #9): lumang DONE na UNKNOWN (bago ang petsa ng rule) = exempt, pati kapag na-reset ang lot_tracking.json
            changed |= LotTracker.ApplyGroupOverrides(_state, scan.groupOver);
            changed |= MasterUnitMark.Apply(_state.Rows, scan.units, scan.standard);
            var appliedEdits = new List<string>();
            changed |= LotTracker.ApplyRowEdits(_state, scan.rowEdits, appliedEdits);
            _ = BarcodeHistory.FlushAsync(s);                                // BARCODE-05 (#8): isulat ang history ng Fix galing sa Dashboard
            changed |= LotFileSync.Apply(_state, scan.fileEdits);           // manual na edit sa Excel / CSV = update sa app at Dashboard
            changed |= LotTracker.ApplyShiftOperators(_state, scan.shiftOps, s.Shifts);   // default Operator = shift operator

            if (scan.liveInfo.Count > 0)
            {
                var liveById = _state.Rows.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
                foreach (var (id, time, sl) in scan.liveInfo)
                {
                    if (!liveById.TryGetValue(id, out var lr) || lr.Status != LotConfig.Ongoing) continue;
                    if (time.HasValue && lr.UpdatedAt != time) { lr.UpdatedAt = time; changed = true; }
                    if (sl.HasValue && (lr.Sliders != sl || !lr.SliderLive)) { lr.Sliders = sl; lr.SliderLive = true; changed = true; }
                }
            }

            // EXTENDED: markahan ang lot na nagsimula o natapos habang extended ang shift
            foreach (var r in _state.Rows.Where(r => !r.Extended))
                if (ShiftExtensions.Find(r.Start) != null || (r.End.HasValue && ShiftExtensions.Find(r.End.Value) != null)) { r.Extended = true; changed = true; }

            // Remarks ayon sa Tag at slider count (FOR RE-MEASURE / DONE MEASUREMENT); tinitingnan ang lahat ng row para masunod din ang mga dati
            foreach (var r in _state.Rows) if (LotTracker.AutoTag(r)) changed = true;

            // average ng mga DONE na wala pang average
            var need = LotTracker.NeedAverage(_state).Select(r => (r.Id, r.DataPath)).ToList();
            if (need.Count > 0)
            {
                var averages = await Task.Run(() =>
                    need.Select(n => (n.Id, Avg: LotScanner.ReadAverage(n.DataPath), Sl: LotScanner.ReadSliderCount(n.DataPath))).ToList());

                if (!ReferenceEquals(s, _settings)) return;
                var byId = _state.Rows.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
                foreach (var (id, avg, sl) in averages)
                {
                    if (!byId.TryGetValue(id, out var row)) continue;
                    if (avg.HasValue) { row.Average = avg; row.AverageRule = LotConfig.AverageRule; }     // isang beses na recompute ng mga lot na luma ang rule
                    if (sl.HasValue)
                    {
                        row.Sliders = sl;           // pinal na bilang (DONE na)
                        row.SliderLive = false;
                    }
                    LotTracker.AutoTag(row);        // automatic Tag: slider count < 30 = Incomplete (hindi ginagalaw kung ang user ang nagtakda)
                    if (!avg.HasValue || !sl.HasValue) row.AverageTries++;
                    changed = true;
                }
            }

            if (changed)
            {
                Render();
                await SaveAsync();
                // S4-16: pagkatapos lang mai-save ang lot_tracking.json, alisin sa row_edits.json ang mga nailapat na
                if (appliedEdits.Count > 0) await Task.Run(() => LotTracker.ConsumeRowEdits(s, appliedEdits));
            }
            else
            {
                UpdateInfo();
            }
            CheckBarcodePrompt();       // BARCODE-01 / 05: ONGOING o kalalabas lang na DONE na lot na walang barcode = popup
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    // ---------- BARCODE-01: popup ng BARCODE REQUIRED ----------

    private BarcodeRequiredWindow? _barcodeWin;

    /// <summary>
    /// Kapag may ONGOING na row na NO BARCODE (walang barcode at walang override), ilabas ang popup (isa lang sa isang pagkakataon).
    /// Kapag naayos na ang row sa ibang paraan (hal. sa BARCODE box ng table), isara ang popup.
    /// </summary>
    private void CheckBarcodePrompt()
    {
        if (_headless) return;          // rescan_all.bat: walang window
        TryApplyAutoLot();              // AUTO LOT TRACKING: sagot ng operator (Operator / Barcode / Trial) para sa bagong row
        if (_barcodeWin != null)
        {
            var open = _barcodeWin.Row;
            if (!open.NeedsBarcode || !_state.Rows.Contains(open))
            {
                var w = _barcodeWin;
                _barcodeWin = null;
                w.ForceClose();
            }
            return;
        }

        // BARCODE-05 (#1): pati ang DONE na lot na kalalabas lang (hindi ang mga luma); ONGOING muna, saka ang pinakamatagal na naghihintay
        var row = _state.Rows.Where(r => r.NeedsBarcodeNow).OrderByDescending(r => r.IsOngoing).ThenBy(r => r.Start).FirstOrDefault();
        if (row == null) return;

        var win = new BarcodeRequiredWindow(row, choice => _ = ApplyBarcodeChoiceAsync(row, choice), code => InUseWarning(row, code));
        var host = Window.GetWindow(this);
        if (host != null) host.Closed += (_, _) => win.ForceClose();         // isinasara ang app: huwag harangan
        _barcodeWin = win;
        win.Show();
    }

    // ---------- AUTO LOT TRACKING: ilapat ang sagot ng operator sa bagong row ----------

    private bool _autoLotBusy;

    /// <summary>Para sa prompt: nagamit na ba ang barcode sa Lot tracking? Null = bago. (Babala lang.)</summary>
    public string? AutoLotUsedWarning(string code)
    {
        var rows = _state.Rows.Where(r => !r.Unknown && string.Equals(r.Barcode, code, StringComparison.OrdinalIgnoreCase)).OrderByDescending(r => r.Start).ToList();
        return rows.Count == 0 ? null : $"This barcode was already measured {rows.Count}x (last: {rows[0].StartText}).";
    }

    /// <summary>Para sa prompt: hindi pa ba tapos ang lot na may barcode na ito (ONGOING, o kulang ang slider count)? Null = mukhang tapos na.</summary>
    public string? AutoLotOpenInfo(string code)
    {
        var last = _state.Rows.Where(r => !r.Unknown && string.Equals(r.Barcode, code, StringComparison.OrdinalIgnoreCase)).OrderByDescending(r => r.Start).FirstOrDefault();
        if (last == null) return null;
        if (last.IsOngoing) return "still ONGOING";
        if (last.Sliders.HasValue && last.Sliders.Value < 30) return $"only {last.Sliders.Value} sliders measured";
        return null;
    }

    /// <summary>
    /// May sagot (pending) mula sa Auto lot tracking prompt? Ilapat sa pinakaunang row na nagsimula pagkatapos nito (1 minutong palugit sa orasan):
    /// Lot = Operator (kung blangko) at Barcode (kung walang barcode ang row; ang barcode na galing sa machine file ay hindi pinapalitan);
    /// Trial = OVERRIDE na "Test / trial run" (kung walang barcode). Isang pending = isang row; ang ulit na measurement ng parehong lot ay may sariling prompt.
    /// </summary>
    private void TryApplyAutoLot()
    {
        if (_autoLotBusy) return;
        var s = _settings;
        var p = AutoLotSession.Peek(s);
        if (p == null) return;
        var row = _state.Rows.Where(r => r.Start >= p.At.AddMinutes(-1)).OrderBy(r => r.Start).FirstOrDefault();
        if (row == null) return;                       // wala pang bagong row; maghihintay (hanggang PendingMinutes)
        AutoLotSession.ClearPending(s);
        _autoLotBusy = true;
        _ = ApplyAutoLotAsync(row, p);
    }

    private async Task ApplyAutoLotAsync(LotRow row, AutoLotPending p)
    {
        try
        {
            static bool NoName(string op) => string.IsNullOrWhiteSpace(op) || op == "DS-OPERATOR" || op == "NS-OPERATOR";
            if (p.Mode == AutoLotMode.Lot && p.Operator.Length > 0 && NoName(row.Operator)) row.Operator = p.Operator;

            // Re-measure (error): markahan ang nauna at pumalyang measurement ng parehong barcode bilang RETRY (hindi madoble sa lot)
            if (p.Mode == AutoLotMode.Lot && p.Retry && p.Barcode.Length > 0)
            {
                var prev = _state.Rows
                    .Where(r => !ReferenceEquals(r, row) && !r.Unknown && r.Start < row.Start && string.Equals(r.Barcode, p.Barcode, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(r => r.Start).FirstOrDefault();
                if (prev != null && !(prev.Note ?? "").Contains("RETRY", StringComparison.Ordinal))
                    prev.Note = ((prev.Note ?? "").Trim().Length > 0 ? prev.Note + " | " : "") + "RETRY: measurement failed, re-measured at " + row.Start.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            // huwag galawin ang popup ng ibang row (ang ApplyBarcodeChoiceAsync ay nagbabalik ng _barcodeWin sa null)
            var other = _barcodeWin != null && !ReferenceEquals(_barcodeWin.Row, row) ? _barcodeWin : null;
            if (_barcodeWin != null && other == null) { var w = _barcodeWin; _barcodeWin = null; w.ForceClose(); }

            if (row.NeedsBarcode && p.Mode == AutoLotMode.Lot && p.Barcode.Length > 0)
                await ApplyBarcodeChoiceAsync(row, new BarcodeChoice(p.Barcode, null));
            else if (row.NeedsBarcode && p.Mode == AutoLotMode.Trial)
                await ApplyBarcodeChoiceAsync(row, new BarcodeChoice(null, "Test / trial run"));
            else
                await AfterEditAsync();                // Operator lang ang nabago (o walang kailangan)

            if (other != null) _barcodeWin = other;
        }
        catch (Exception ex) { ErrorTrap.Log("Auto lot apply", ex); }
        finally { _autoLotBusy = false; }
    }

    /// <summary>BARCODE-05 (#6): babala kung ginagamit na ang barcode ng ibang ONGOING / bagong lot sa machine na ito. Null = walang babala.</summary>
    private string? InUseWarning(LotRow row, string code)
    {
        var other = LotTracker.FindBarcodeInUse(_state, row, code);
        return other == null ? null
            : $"This barcode is already used by another {(other.IsOngoing ? "ONGOING" : "recent")} lot ({other.MachineText}, started {other.StartText}).";
    }

    private async Task ApplyBarcodeChoiceAsync(LotRow row, BarcodeChoice choice)
    {
        _barcodeWin = null;
        if (!string.IsNullOrEmpty(choice.Barcode))
        {
            BarcodeHistory.Add(row.Unknown ? "SET" : "CHANGE", row, row.Barcode, choice.Barcode!, "", BarcodeHistory.ThisUser);
            row.Barcode = choice.Barcode!;
            row.Unknown = false;
            row.OverrideReason = ""; row.OverrideAt = null; row.OverrideBy = "";
            ShowEdit($"Barcode set to {choice.Barcode}.", true);
        }
        else if (!string.IsNullOrWhiteSpace(choice.OverrideReason))
        {
            row.OverrideReason = choice.OverrideReason!.Trim();
            row.OverrideAt = DateTime.Now;
            row.OverrideBy = Environment.MachineName + " / " + Environment.UserName;
            BarcodeHistory.Add("OVERRIDE", row, row.Barcode, row.Barcode, row.OverrideReason, row.OverrideBy);
            ShowEdit($"OVERRIDE saved for {row.Barcode}: {row.OverrideReason}", true);
        }
        LotTracker.AutoGroup(row);
        _ = BarcodeHistory.FlushAsync(_settings);
        await AfterEditAsync();
    }

    // ---------- cleanup (Sec 10) ----------

    /// <summary>
    /// Alisin ang DONE na rows na mas luma sa retention (LotDays ng Cleanup settings), i-save sa Saving at Server, at i-log.
    /// Sa UI thread ito tinatawag at hinihintay ang tumatakbong refresh, kaya hindi nagbabanggaan ang dalawa. Ibabalik ang bilang na inalis; -1 kung hindi natuloy.
    /// </summary>
    public async Task<int> PruneAsync(AppSettings s, DateTime now)
    {
        if (!_started) return 0;
        for (int i = 0; i < 30 && _busy == 1; i++) await Task.Delay(500);
        if (Interlocked.Exchange(ref _busy, 1) == 1) return -1;         // abala pa: susunod na takbo
        try
        {
            int days = Math.Max(CleanupSettings.MinDays, s.Cleanup?.LotDays ?? CleanupSettings.DefaultDays);
            var removed = LotTracker.Prune(_state, now.AddDays(-days));
            if (removed.Count == 0) return 0;

            CleanupService.LogLotRows(s, now, removed);
            Render();
            await SaveAsync();
            return removed.Count;
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Lot tracking cleanup", ex);
            return -1;
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    // ---------- save ----------

    private async Task SaveAsync()
    {
        await _saveGate.WaitAsync();
        try
        {
            var s = _settings;
            var json = LotTracker.ToJson(_state);
            var csv = LotTracker.ToCsv(_state);
            var res = await Task.Run(() => LotTracker.Save(s, json, csv));
            LotFileSync.WroteMirror(s, LotConfig.Folder, LotConfig.CsvFile, _state.Rows.ToList(), res);
            var monitorRows = _state.Rows.ToList();                 // T14: Lot Monitoring sa sariling subfolder (lot_monitoring)
            await Task.Run(() => LotMonitoringExport.Save(s, monitorRows));
            var groups = await Task.Run(() => LotTracker.SaveGroups(s, monitorRows));        // CSV kada wafer (group), sariling subfolder
            _serverPending = !res.ServerOk;
            _filePending = !res.AllOk || !groups.AllOk || LotMonitoringExport.Pending;

            var time = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
            SaveStatus.Text = !_filePending
                ? $"Saved to Saving path and Server path at {time}. {GroupLotMonitoringExport.WrittenText()}".TrimEnd()
                : $"Saved at {time}, but not everywhere: {res.Error ?? groups.Error ?? "a Lot Monitoring file is open or not reachable"}. It will be retried automatically.";
        }
        catch (Exception ex)
        {
            _serverPending = true;
            _filePending = true;
            ErrorTrap.Log("Lot tracking save", ex);
        }
        finally
        {
            _saveGate.Release();
        }
    }

    // ---------- display ----------

    private void Render()
    {
        if (!_started) return;

        // isalang ulit ang napiling rows pagkatapos mag-refresh
        var selected = LotGrid.SelectedItems.Cast<LotRow>().Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var source = (SourceFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var status = (StatusFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "All";
        var recipe = FillRecipeFilter();      // Sheet5 #182: recipe filter (PROJECT NAME); blangko = All recipes
        var dFrom = LotStart.SelectedDate?.Date;
        var dTo = LotEnd.SelectedDate?.Date;
        if (dFrom.HasValue && dTo.HasValue && dFrom > dTo) (dFrom, dTo) = (dTo, dFrom);     // baligtad ang start/end: ayusin
        var search = LotSearch.Text.Trim();
        bool Matches(LotRow r) => search.Length == 0
            || r.LotUnit.Contains(search, StringComparison.OrdinalIgnoreCase)
            || r.Barcode.Contains(search, StringComparison.OrdinalIgnoreCase);
        bool InRange(LotRow r) => (!dFrom.HasValue || r.Start.Date >= dFrom.Value) && (!dTo.HasValue || r.Start.Date <= dTo.Value);

        var rows = _state.Rows
            .Where(r => source == "All" || r.Source == source)
            .Where(r => status == "All" || r.Status == status)
            .Where(r => recipe.Length == 0 || string.Equals(r.ProjectName, recipe, StringComparison.OrdinalIgnoreCase))
            .Where(InRange)
            .Where(Matches)
            .OrderByDescending(r => r.Start).ThenBy(r => r.Id).ToList();

        LotFormat.ApplyMeasNo(_state.Rows);  // MEAS. NO.: kinukuwenta sa lahat ng rows, hindi sa naka-filter
        LotFormat.ApplyMerge(rows);          // DATE / WAFER / BARCODE / OPERATOR: naka-merge sa unang row ng magkakasunod na pareho
        LotGrid.ItemsSource = rows;
        _rendering = true;       // ang kusang pag-isalang ng rows ay hindi galing sa user: huwag mag-prompt ng barcode
        try { foreach (var r in rows) if (selected.Contains(r.Id)) LotGrid.SelectedItems.Add(r); }
        finally { _rendering = false; }

        // Previous measurements: ang talagang na-measure lang (DONE at hindi Incomplete) sa DS ng araw na ito; sumusunod sa Source filter.
        // Night shift: ang DS ng parehong petsa ng shift (kahit lampas na ng hatinggabi).
        var dsDay = ShiftAssigner.Assign(DateTime.Now, _settings.Shifts).DayKey;
        var prev = _state.Rows
            .Where(r => source == "All" || r.Source == source)
            .Where(r => r.Status == LotConfig.Done && !(r.Sliders < LotConfig.IncompleteBelow))
            .Where(Matches)
            .Where(r => ShiftAssigner.Assign(r.Start, _settings.Shifts).Key == dsDay + "|Morning")
            .OrderByDescending(r => r.End ?? r.Start).ThenBy(r => r.Id).ToList();
        PrevGrid.ItemsSource = prev;
        PrevInfo.Text = $"{prev.Count} finished measurement(s)  |  DS {dsDay}";

        RenderGroups();
        RenderTags();
        UpdateInfo();
    }

    private bool _fillingRecipe;

    /// <summary>Sheet5 #182: punuin ang Recipe filter ng mga recipe (PROJECT NAME) na nasa lot tracking; nananatili ang pinili. Blangko = All recipes.</summary>
    private string FillRecipeFilter()
    {
        var keep = (RecipeFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        var wanted = new List<string> { "" };
        wanted.AddRange(_state.Rows.Select(r => r.ProjectName ?? "").Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
        var current = RecipeFilter.Items.OfType<ComboBoxItem>().Select(i => i.Tag as string ?? "").ToList();
        if (!current.SequenceEqual(wanted, StringComparer.Ordinal))
        {
            _fillingRecipe = true;
            try
            {
                RecipeFilter.Items.Clear();
                foreach (var r in wanted) RecipeFilter.Items.Add(new ComboBoxItem { Content = r.Length == 0 ? "All recipes" : r, Tag = r });
                RecipeFilter.SelectedItem = RecipeFilter.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as string ?? "") == keep) ?? RecipeFilter.Items[0];
            }
            finally { _fillingRecipe = false; }
        }
        return (RecipeFilter.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
    }

    private void UpdateInfo()
    {
        var s = _settings;
        string P(string? v) => string.IsNullOrWhiteSpace(v) ? "(not set)" : v.Trim();
        PathText.Text = $"Data source 2: {P(s.DataSource2)}\nData source 3: {P(s.DataSource3)}";
        if (string.IsNullOrWhiteSpace(s.DataSource2) || string.IsNullOrWhiteSpace(s.DataSource3))
        {
            InfoText.Text = "Data source 2 and Data source 3 are not both set yet. Set them in Settings (Change) so lots can be tracked.";
            return;
        }

        int n2 = _state.Rows.Count(r => r.Source == LotConfig.Ds2);
        int n3 = _state.Rows.Count(r => r.Source == LotConfig.Ds3);
        int ongoing = _state.Rows.Count(r => r.Status == LotConfig.Ongoing);
        int unknown = _state.Rows.Count(r => r.NeedsBarcode);
        int overrides = _state.Rows.Count(r => r.HasOverride);
        var text = $"Data source 2: {n2} lots   |   Data source 3: {n3} lots   |   {ongoing} ongoing"
                 + (unknown > 0 ? $"   |   {unknown} NO BARCODE (set it below; not included in Excel / Endorsement)" : "")
                 + (overrides > 0 ? $"   |   OVERRIDE: {overrides}" : "")
                 + "   |   checks for new files every 5 seconds.";
        InfoText.Text = text;
    }

    private static string AverageOf(IEnumerable<LotRow> rows)
    {
        var values = rows.Where(r => r.Average.HasValue).Select(r => r.Average!.Value).ToList();
        return values.Count == 0 ? "-" : values.Average().ToString("0.0000", CultureInfo.InvariantCulture);
    }

    private static string Barcodes(List<LotRow> rows)
    {
        if (rows.Count == 0) return "(empty)";
        var shown = rows.OrderByDescending(r => r.Start).Take(MaxMembersShown).Select(r => r.Barcode);
        var text = string.Join(", ", shown);
        return rows.Count > MaxMembersShown ? text + $" ... (+{rows.Count - MaxMembersShown})" : text;
    }

    private void RenderGroups()
    {
        var names = new List<string> { LotConfig.Ungrouped };
        names.AddRange(_state.Groups.Where(g => !string.Equals(g, LotConfig.Ungrouped, StringComparison.OrdinalIgnoreCase)));

        var cards = new List<LotCard>();
        foreach (var name in names)
        {
            var members = _state.Rows
                .Where(r => string.Equals(string.IsNullOrWhiteSpace(r.Group) ? LotConfig.Ungrouped : r.Group,
                                          name, StringComparison.OrdinalIgnoreCase)).ToList();
            cards.Add(new LotCard
            {
                Name = name,
                Header = $"{name}  -  {members.Count} lot(s)  -  average {AverageOf(members)}",
                Members = Barcodes(members),
            });
        }
        GroupList.ItemsSource = cards;
    }

    private void RenderTags()
    {
        var cards = new List<LotCard>();
        foreach (var tag in LotConfig.Tags.Where(t => t.Length > 0))
        {
            var members = _state.Rows.Where(r => r.Tag == tag).ToList();
            if (members.Count == 0) continue;
            cards.Add(new LotCard
            {
                Name = tag,
                Header = $"{tag}  -  {members.Count} lot(s)  -  average {AverageOf(members)}",
                Members = Barcodes(members),
            });
        }
        if (cards.Count == 0)
            cards.Add(new LotCard { Header = "No tagged lots yet", Members = "" });
        TagList.ItemsSource = cards;
    }

    // ---------- filter / refresh ----------

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_started) return;
        Render();
    }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_started || _fillingRecipe || e.OriginalSource != sender) return;
        Render();
    }

    private void Date_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (!_started) return;
        Render();
    }

    private void ClearDates_Click(object sender, RoutedEventArgs e)
    {
        LotStart.SelectedDate = null;       // magti-trigger ng Render sa Date_Changed
        LotEnd.SelectedDate = null;
        if (_started) Render();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => _ = TickAsync();

    // ---------- RESCAN ALL: manual na ulit-basa ng lahat ng Data source ----------

    private async void Rescan_Click(object sender, RoutedEventArgs e)
    {
        if (!_started) return;
        if (MessageBox.Show("Rescan all data sources now?\n\nThis re-reads Data source 2, 3, 4 and 5, fills in the missing slider counts, averages, recipes and automatic tags, " +
                "and updates this PC, the Server path and the Dashboard PCs.\nYour own edits (Tag, Status, Operator, Remarks, groups, barcode) are kept.",
                "RESCAN ALL", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        RescanButton.IsEnabled = false;
        try { await RescanAsync(); }
        catch (Exception ex)
        {
            ErrorTrap.Log("Lot tracking rescan", ex);
            SaveStatus.Text = "Rescan failed: " + ex.Message;
        }
        finally { RescanButton.IsEnabled = true; }
    }

    private static (int Total, int Incomplete, int WithRecipe, int WithSliders, int WithAverage, int NoData) Snapshot(LotState st)
    {
        var rows = st.Rows;
        return (rows.Count,
                rows.Count(r => r.Tag == LotConfig.Incomplete),
                rows.Count(r => r.Recipe.Length > 0),
                rows.Count(r => r.Sliders.HasValue),
                rows.Count(r => r.Average.HasValue),
                rows.Count(r => r.Status == LotConfig.Done && (!r.Sliders.HasValue || !r.Average.HasValue)));
    }

    /// <summary>
    /// Dahilan: simula nang madagdag ang Data source 5, may mga lot na hindi kumpleto ang tagging (slider count / Incomplete / recipe). Ang normal na refresh ay
    /// hindi na muling binabasa ang DONE na lot na naubos na ang subok (MaxAverageTries) at hindi nagse-stamp ng recipe sa lumang row.
    /// Ang RESCAN: (1) binabasa ulit ang Current.ini (DS5), (2) binabalik sa 0 ang subok ng lahat ng DONE na lot para basahin ulit ang slider count at average,
    /// (3) nilalagyan ng recipe ang lahat ng lot na walang recipe, (4) pinapatakbo ang buong normal na refresh (scan ng DS2 / DS3, END TIME, Status, Master Unit sa DS4,
    /// edit ng Dashboard / Excel, automatic Tag at Remarks), (5) isinusulat sa Saving at Server kahit walang nagbago, para mabasa ulit ng Dashboard PCs at LEAD PC.
    /// Walang binubura at hindi ginagalaw ang manual na Status, Tag, Operator, Remarks, group at barcode ng user.
    /// </summary>
    private async Task RescanAsync()
    {
        var s = _settings;
        SaveStatus.Text = "Rescanning all data sources...";

        for (int i = 0; i < 60 && _busy == 1; i++) await Task.Delay(500);      // hintayin ang tumatakbong refresh
        if (_busy == 1) { SaveStatus.Text = "Rescan was not started because a refresh is still running. Please try again."; return; }

        // (1) Data source 5: Current.ini, kahit hindi nagbago ang file
        await Task.Run(() => RecipeReader.ForceRefresh(s));
        if (!ReferenceEquals(s, _settings)) return;

        var before = Snapshot(_state);

        // (2) ulitin ang pagbasa ng slider count at average ng lahat ng DONE na lot na may data file (AverageRule = 0 = kailangan ulit basahin)
        foreach (var r in _state.Rows.Where(r => r.Status == LotConfig.Done && r.DataPath.Length > 0))
        {
            r.AverageTries = 0;
            r.AverageFileTime = null;
            r.AverageRule = 0;
        }
        // (3) recipe ng lot na walang recipe (ang Merge ay nagse-stamp lang ng row na nasa scan)
        foreach (var r in _state.Rows) RecipeReader.Stamp(r);

        // (4) ang buong normal na refresh
        await RefreshAsync();
        for (int i = 0; i < 120 && _busy == 1; i++) await Task.Delay(500);
        if (!ReferenceEquals(s, _settings)) return;

        // (4b) recipe name na nakasulat sa mismong DATA file ng lot (Recipe name, ikatlong linya): ito ang mas tumpak kaysa sa hula mula sa oras ng Current.ini,
        //      kaya napupunan din ang mga lumang lot na nasukat bago nabasa ang Data source 5. Ang lot na walang mababasang recipe sa file ay hindi ginagalaw.
        var withFile = _state.Rows.Where(r => r.DataPath.Length > 0).Select(r => (r.Id, r.DataPath)).ToList();
        var fileRecipes = await Task.Run(() => withFile.Select(x => (x.Id, Recipe: LotRecipeFile.Read(x.DataPath))).ToList());
        if (!ReferenceEquals(s, _settings)) return;
        var rowsById = _state.Rows.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        int fromFile = 0, recipeFixed = 0;
        foreach (var (id, fileRecipe) in fileRecipes)
        {
            if (fileRecipe.Length == 0 || !rowsById.TryGetValue(id, out var lot)) continue;
            fromFile++;
            if (!string.Equals(lot.Recipe, fileRecipe, StringComparison.Ordinal)) { lot.Recipe = fileRecipe; recipeFixed++; }
            RecipeReader.Stamp(lot);          // hatiin ayon sa Settings: Project, Project model, Project name, Bar type
        }
        if (recipeFixed > 0) _state.UpdatedAt = DateTime.Now;

        // (4c) hulaan ang recipe ng mga panahong walang tunay na talaan (bago nabasa ang Data source 5) mula sa recipe ng mga lot, para sa Master, Calibration at Trend
        var forHistory = fileRecipes.Where(f => f.Recipe.Length > 0 && rowsById.ContainsKey(f.Id))
            .Select(f => (Start: rowsById[f.Id].Start, End: rowsById[f.Id].End, Recipe: f.Recipe)).ToList();
        int inferredPoints = await Task.Run(() => RecipeHistory.BackfillFromLots(s, forHistory));

        // (5) isulat kahit walang nagbago
        Render();
        await SaveAsync();
        await SyncGroupExcelAsync();

        var after = Snapshot(_state);
        var unreachable = await Task.Run(() =>
        {
            var list = new List<string>();
            foreach (var (name, path) in new[] { ("Data source 2", s.DataSource2), ("Data source 3", s.DataSource3), ("Data source 4", s.DataSource4), ("Data source 5", s.DataSource5) })
            {
                var p = (path ?? "").Trim();
                if (p.Length == 0) continue;
                bool ok = name == "Data source 5" ? RecipeReader.ResolveFile(p) != null : Directory.Exists(p);
                if (!ok) list.Add(name);
            }
            return list;
        });

        var time = DateTime.Now.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture);
        int added = after.Total - before.Total;
        var text = $"Rescan done at {time}: {after.Total} lots ({(added >= 0 ? "+" : "")}{added} new). " +
                   $"Slider count {before.WithSliders} -> {after.WithSliders}, average {before.WithAverage} -> {after.WithAverage}, " +
                   $"recipe {before.WithRecipe} -> {after.WithRecipe} ({fromFile} read from the data files, {recipeFixed} changed), Incomplete tag {before.Incomplete} -> {after.Incomplete}.";
        if (inferredPoints >= 0) text += $" Recipe of older Master / Calibration / Trend records: {inferredPoints} recipe period(s) inferred from the lots.";
        if (after.NoData > 0) text += $" {after.NoData} DONE lot(s) still have no slider count or average (data file missing or has no Summary).";
        if (unreachable.Count > 0) text += " Not reachable / not found: " + string.Join(", ", unreachable) + ".";
        text += (_serverPending || _filePending)
            ? " Some files are not written yet (open in Excel or Server not reachable); they will be retried automatically."
            : " Saved to the Saving path and Server path; the Dashboard PCs will pick it up on their next refresh.";
        SaveStatus.Text = text;
        if (!_headless)
            MessageBox.Show(text, "RESCAN ALL", MessageBoxButton.OK, (unreachable.Count > 0 || _serverPending || _filePending) ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void Extend_Click(object sender, RoutedEventArgs e)
    {
        int hours = ExtendHours.SelectedIndex + 1;
        if (MessageBox.Show($"Extend the shift by {hours} hour(s) after its end time?", "EXTEND SHIFT",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        var item = ShiftExtensions.Start(_settings.Shifts, hours, DateTime.Now);
        MessageBox.Show(item == null ? "The extension could not be saved."
                : $"{item.Name} shift {item.DayKey} is EXTENDED until {item.Until:hh:mm tt}.",
            "EXTEND SHIFT", MessageBoxButton.OK, item == null ? MessageBoxImage.Warning : MessageBoxImage.Information);
        _ = TickAsync();
    }

    // ---------- pag-edit ng napiling rows ----------

    private List<LotRow> SelectedRows() => LotGrid.SelectedItems.Cast<LotRow>().ToList();

    private void ShowEdit(string text, bool ok)
    {
        EditStatus.Text = text;
        EditStatus.Foreground = (Brush)FindResource(ok ? "OkBrush" : "BadBrush");
        EditStatus.Visibility = Visibility.Visible;
    }

    private async Task AfterEditAsync()
    {
        Render();
        await SaveAsync();
    }

    private bool _filling;                                   // true habang kinakarga ng code ang mga box (hindi ito "binago ng user")
    private readonly HashSet<string> _dirty = new();         // mga box na binago ng user at hindi pa naa-APPLY

    private void Field_Changed(object sender, EventArgs e)
    {
        if (!_filling && sender is FrameworkElement { Name.Length: > 0 } fe) _dirty.Add(fe.Name);
    }

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var one = LotGrid.SelectedItems.Count == 1 ? LotGrid.SelectedItem as LotRow : null;
        if (one == null) return;
        FillFields(one);
        if (!_rendering) PromptBarcodeIfMissing(one);
    }

    private bool _rendering;                 // true habang ibinabalik ng Render() ang napiling rows
    private string _promptedBarcodeId = "";  // huling row na pinag-prompt ng barcode (para hindi paulit-ulit)

    /// <summary>Walang valid na barcode ang row (UNKNOWN-n / blangko): hingin ang barcode (scan o manual) at ituon agad ang BARCODE box.</summary>
    private static bool NeedsBarcode(LotRow r) => r.Unknown || r.Barcode.Trim().Length == 0;   // BARCODE-06: walang hinihinging hugis (hal. P2530)

    private void PromptBarcodeIfMissing(LotRow row, bool force = false)
    {
        if (!NeedsBarcode(row)) { _promptedBarcodeId = ""; return; }
        if (!force && string.Equals(_promptedBarcodeId, row.Id, StringComparison.OrdinalIgnoreCase)) return;
        _promptedBarcodeId = row.Id;
        ShowEdit("Barcode needed: scan the barcode or type it, then press Enter.", false);
        Dispatcher.BeginInvoke(new Action(() => { BarcodeBox.Focus(); BarcodeBox.SelectAll(); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void FillFields(LotRow one)
    {
        _filling = true;
        try
        {
            void T(TextBox tb, string v) { if (!tb.IsKeyboardFocusWithin) { tb.Text = v; _dirty.Remove(tb.Name); } }   // huwag burahin ang tina-type
            T(NoteBox, one.Note); T(OperatorBox, one.Operator); T(LotUnitBox, one.LotUnit); T(WaferBox, one.Wafer);
            T(RowbarBox, one.RowbarNo); T(BlockBox, one.Block); T(MeasNoBox, one.MeasNoText); T(MachineBox, one.Machine);
            BarTypeBox.SelectedIndex = one.BarType == "LB" ? 1 : one.BarType == "MB" ? 2 : 0;
            StatusBox.SelectedIndex = !one.StatusManual ? 0 : one.IsOngoing ? 1 : 2;
            var idx = Array.IndexOf(LotConfig.Tags, one.Tag);
            TagBox.SelectedIndex = idx < 0 ? 0 : idx;
            _dirty.Remove(nameof(BarTypeBox)); _dirty.Remove(nameof(StatusBox)); _dirty.Remove(nameof(TagBox));
        }
        finally { _filling = false; }
    }

    private void BarcodeBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SetBarcode_Click(sender, e);        // scanner: karaniwang may Enter sa dulo
    }

    private async void SetBarcode_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        var code = BarcodeBox.Text.Trim();
        if (rows.Count != 1) { ShowEdit("Select exactly one row to set its barcode.", false); return; }
        if (code.Length == 0) { ShowEdit("Scan or type the barcode first.", false); return; }
        if (!ConfirmNewBarcode(rows[0], code)) return;       // BARCODE-05 (#6): balido ang hugis; babala kung ginagamit na

        BarcodeHistory.Add(rows[0].Unknown ? "SET" : "CHANGE", rows[0], rows[0].Barcode, code, "", BarcodeHistory.ThisUser);      // BARCODE-05 (#8)
        rows[0].Barcode = code;
        rows[0].Unknown = false;
        rows[0].OverrideReason = "";         // BARCODE-01: may totoong barcode na, wala nang OVERRIDE
        rows[0].OverrideAt = null; rows[0].OverrideBy = "";
        _ = BarcodeHistory.FlushAsync(_settings);
        BarcodeBox.Clear();
        ShowEdit($"Barcode set to {code}.", true);
        await AfterEditAsync();
    }

    /// <summary>BARCODE-05 (#6): suriin ang bagong barcode ng row. Maling hugis = mensahe at hindi tuloy; ginagamit na ng ibang ONGOING / bagong lot = tanong (Yes para ituloy).</summary>
    private bool ConfirmNewBarcode(LotRow row, string code)
    {
        var bad = LotFormat.CheckBarcode(code);
        if (bad != null) { ShowEdit(bad, false); return false; }
        var warn = InUseWarning(row, code);
        if (warn == null) return true;
        var host = Window.GetWindow(this);
        var ans = host == null
            ? MessageBox.Show(warn + "\n\nUse it anyway?", "BMWW", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            : MessageBox.Show(host, warn + "\n\nUse it anyway?", "BMWW", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        return ans == MessageBoxResult.Yes;
    }

    private async void SetTag_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0) { ShowEdit("Select at least one row first.", false); return; }

        var tag = TagBox.SelectedIndex >= 0 ? LotConfig.Tags[TagBox.SelectedIndex] : "";
        foreach (var r in rows)
        {
            r.Tag = tag;
            r.TagManual = tag.Length > 0;           // may pinili = ang user na ang masusunod; blangko = balik sa automatic
            r.TagAuto = false;
            LotTracker.AutoTag(r);          // blangko = automatic ulit; may Tag = Remarks ay FOR RE-MEASURE
        }
        ShowEdit(tag.Length == 0 ? $"Tag set back to automatic on {rows.Count} row(s)." : $"Tag \"{tag}\" set on {rows.Count} row(s).", true);
        await AfterEditAsync();
    }

    private void OperatorBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SetOperator_Click(sender, e);
    }

    private async void SetOperator_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0) { ShowEdit("Select at least one row first.", false); return; }

        var op = OperatorBox.Text.Trim();
        foreach (var r in rows) r.Operator = op;
        ShowEdit(op.Length == 0 ? $"Operator cleared on {rows.Count} row(s)." : $"Operator \"{op}\" set on {rows.Count} row(s).", true);
        await AfterEditAsync();
    }

    private async void SetBarType_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0) { ShowEdit("Select at least one row first.", false); return; }

        var type = BarTypeBox.SelectedIndex == 1 ? "LB" : BarTypeBox.SelectedIndex == 2 ? "MB" : "";
        foreach (var r in rows) { r.BarType = type; LotTracker.AutoTag(r); }
        ShowEdit(type.Length == 0 ? $"Bar type set back to automatic on {rows.Count} row(s)." : $"Bar type {type} set on {rows.Count} row(s).", true);
        await AfterEditAsync();
    }

    private async void SetStatus_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0) { ShowEdit("Select at least one row first.", false); return; }

        int pick = StatusBox.SelectedIndex;
        foreach (var r in rows)
        {
            if (pick == 1)                                   // ONGOING (user)
            {
                r.Status = LotConfig.Ongoing; r.End = null; r.StatusManual = true;
            }
            else if (pick == 2)                              // DONE (user)
            {
                r.Status = LotConfig.Done; r.End ??= DateTime.Now; r.StatusManual = true;
            }
            else r.StatusManual = false;                     // automatic ulit (Method A / B ang magpapasya)
            LotTracker.AutoTag(r);
        }
        ShowEdit(pick == 0 ? $"Status set back to automatic on {rows.Count} row(s)."
                           : $"Status {(pick == 1 ? LotConfig.Ongoing : LotConfig.Done)} set on {rows.Count} row(s).", true);
        await AfterEditAsync();
    }

    private async void SetNote_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0) { ShowEdit("Select at least one row first.", false); return; }

        var note = NoteBox.Text.Trim();
        foreach (var r in rows) r.Note = note;
        ShowEdit($"Remarks saved on {rows.Count} row(s).", true);
        await AfterEditAsync();
    }

    // ---------- APPLY: Lot unit / Wafer / Rowbar No. / Block / Meas. No. / Machine name at iba pa (lahat puwedeng baguhin ng user; Date, oras at Average ay hindi) ----------

    private void EditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ApplyAll_Click(sender, e);
    }

    /// <summary>Kung may naka-set na buong Lot unit at isang bahagi lang ang babaguhin: ilipat muna ang Lot unit sa Wafer / Rowbar / Block para hindi mawala ang iba.</summary>
    private static void SplitLotUnit(LotRow r)
    {
        if (r.LotUnitEdit.Length == 0) return;
        if (LotFormat.Part(r.LotUnitEdit, "w").Length > 0)
        {
            r.WaferEdit = r.Wafer; r.RowbarEdit = r.RowbarNo; r.BlockEdit = r.Block;
        }
        r.LotUnitEdit = "";
    }

    /// <summary>APPLY: isinasave sa napiling rows ang mga field na binago lang ng user. Blangko sa binagong box = balik sa automatic.</summary>
    private async void ApplyAll_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count == 0) { ShowEdit("Select at least one row first.", false); return; }
        bool D(string name) => _dirty.Contains(name);

        // i-check muna lahat bago may baguhin
        var barcode = BarcodeBox.Text.Trim();
        bool doBarcode = D(nameof(BarcodeBox)) && barcode.Length > 0;
        if (doBarcode && rows.Count != 1) { ShowEdit("Select exactly one row to set its barcode.", false); return; }
        if (doBarcode && !ConfirmNewBarcode(rows[0], barcode)) return;       // BARCODE-05 (#6)
        int? meas = null;
        if (D(nameof(MeasNoBox)) && MeasNoBox.Text.Trim().Length > 0)
        {
            if (!int.TryParse(MeasNoBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n <= 0)
            { ShowEdit("Meas. No. must be a whole number greater than 0 (or empty for automatic).", false); return; }
            meas = n;
        }

        var done = new List<string>();
        if (doBarcode)
        {
            BarcodeHistory.Add(rows[0].Unknown ? "SET" : "CHANGE", rows[0], rows[0].Barcode, barcode, "", BarcodeHistory.ThisUser);      // BARCODE-05 (#8)
            rows[0].Barcode = barcode; rows[0].Unknown = false; rows[0].OverrideReason = ""; rows[0].OverrideAt = null; rows[0].OverrideBy = "";
            _ = BarcodeHistory.FlushAsync(_settings);
            BarcodeBox.Clear(); done.Add("barcode");
        }
        if (D(nameof(LotUnitBox)))
        {
            var v = LotUnitBox.Text.Trim();
            foreach (var r in rows) { r.LotUnitEdit = v; r.WaferEdit = r.RowbarEdit = r.BlockEdit = ""; }
            done.Add("lot unit");
        }
        if (D(nameof(WaferBox)))  { var v = WaferBox.Text.Trim();  foreach (var r in rows) { SplitLotUnit(r); r.WaferEdit = v; }  done.Add("wafer"); }
        if (D(nameof(RowbarBox))) { var v = RowbarBox.Text.Trim(); foreach (var r in rows) { SplitLotUnit(r); r.RowbarEdit = v; } done.Add("rowbar no."); }
        if (D(nameof(BlockBox)))  { var v = BlockBox.Text.Trim();  foreach (var r in rows) { SplitLotUnit(r); r.BlockEdit = v; }  done.Add("block"); }
        if (D(nameof(MeasNoBox))) { foreach (var r in rows) r.MeasNoEdit = meas; done.Add("meas. no."); }
        if (D(nameof(MachineBox))) { var v = MachineBox.Text.Trim(); foreach (var r in rows) r.Machine = v; done.Add("machine name"); }
        if (D(nameof(OperatorBox))) { var v = OperatorBox.Text.Trim(); foreach (var r in rows) r.Operator = v; done.Add("operator"); }
        if (D(nameof(NoteBox))) { var v = NoteBox.Text.Trim(); foreach (var r in rows) r.Note = v; done.Add("remarks"); }
        if (D(nameof(TagBox)))
        {
            var tag = TagBox.SelectedIndex >= 0 ? LotConfig.Tags[TagBox.SelectedIndex] : "";
            foreach (var r in rows)
            {
                r.Tag = tag; r.TagManual = tag.Length > 0; r.TagAuto = false;
                LotTracker.AutoTag(r);          // blangko = automatic ulit; may Tag = Remarks ay FOR RE-MEASURE
            }
            done.Add("tag");
        }
        if (D(nameof(BarTypeBox)))
        {
            var type = BarTypeBox.SelectedIndex == 1 ? "LB" : BarTypeBox.SelectedIndex == 2 ? "MB" : "";
            foreach (var r in rows) { r.BarType = type; LotTracker.AutoTag(r); }
            done.Add("bar type");
        }
        if (D(nameof(StatusBox)))
        {
            int pick = StatusBox.SelectedIndex;
            foreach (var r in rows)
            {
                if (pick == 1) { r.Status = LotConfig.Ongoing; r.End = null; r.StatusManual = true; }
                else if (pick == 2) { r.Status = LotConfig.Done; r.End ??= DateTime.Now; r.StatusManual = true; }
                else r.StatusManual = false;
                LotTracker.AutoTag(r);
            }
            done.Add("status");
        }

        _dirty.Clear();
        if (done.Count == 0) { ShowEdit("Nothing changed. Edit a field first, then press APPLY.", false); return; }
        ShowEdit($"Applied {string.Join(", ", done)} on {rows.Count} row(s).", true);
        await AfterEditAsync();
        if (rows.Count == 1) FillFields(rows[0]);

        // may na-detect / na-type na Wafer, Rowbar No., Block o Lot unit pero walang barcode ang row: hingin ang barcode (scan o manual)
        bool partsEdited = done.Contains("lot unit") || done.Contains("wafer") || done.Contains("rowbar no.") || done.Contains("block");
        if (rows.Count == 1 && partsEdited && NeedsBarcode(rows[0])) PromptBarcodeIfMissing(rows[0], true);
    }

    private async void AttachImage_Click(object sender, RoutedEventArgs e)
    {
        var rows = SelectedRows();
        if (rows.Count != 1) { ShowEdit("Select exactly one row to attach an image.", false); return; }

        var dlg = new OpenFileDialog
        {
            Title = "Attach an image to this lot",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        // kopyahin sa Saving path at Server path para mabasa ng Dashboard (hindi lang path ng orihinal)
        var row = rows[0];
        var name = LotTracker.ImageName(row, dlg.FileName);
        var s = _settings;
        var res = await Task.Run(() => Mirror.CopyFile(s, LotTracker.ImagesFolder, name, dlg.FileName));
        row.ImagePath = dlg.FileName;
        if (res.SavingOk || res.ServerOk) row.ImageFile = name;
        if (!res.ServerOk) _serverPending = true;            // susubukan ulit ang pag-save; tingnan ang Resync sa ibaba
        ShowEdit(res.AllOk ? $"Image attached: {Path.GetFileName(dlg.FileName)} (copied to Saving path and Server path)."
                           : $"Image attached: {Path.GetFileName(dlg.FileName)}, but not copied everywhere: {res.Error}", res.AllOk);
        await AfterEditAsync();
    }

    // ---------- groups (drag and drop) ----------

    private void GroupBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        AddGroup_Click(sender, e);
    }

    private async void AddGroup_Click(object sender, RoutedEventArgs e)
    {
        var name = GroupNameBox.Text.Trim();
        if (name.Length == 0) return;
        if (string.Equals(name, LotConfig.Ungrouped, StringComparison.OrdinalIgnoreCase)
            || _state.Groups.Any(g => string.Equals(g, name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowEdit($"The group \"{name}\" already exists.", false);
            return;
        }

        _state.Groups.Add(name);
        GroupNameBox.Clear();
        await AfterEditAsync();
    }

    private async void DeleteGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: FrameworkElement target } }) return;
        var name = target.Tag as string;
        if (string.IsNullOrEmpty(name) || name == LotConfig.Ungrouped) return;

        foreach (var r in _state.Rows.Where(r => string.Equals(r.Group, name, StringComparison.OrdinalIgnoreCase)))
            r.Group = LotConfig.Ungrouped;
        _state.Groups.RemoveAll(g => string.Equals(g, name, StringComparison.OrdinalIgnoreCase));
        await AfterEditAsync();
    }

    private void Grid_MouseDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(null);

    /// <summary>Double click sa row: buksan ang folder (naka-highlight ang file) at ang file mismo.</summary>
    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // row lang; hindi header o scrollbar. Ang sender ay ang LotGrid o ang PrevGrid (Previous measurements).
        if (sender is not DataGrid grid || e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject src
            || ItemsControl.ContainerFromElement(grid, src) is not DataGridRow { Item: LotRow row }) return;
        e.Handled = true;
        OpenRowbarFile(row);
    }

    /// <summary>Double-click sa rowbar: buksan ang data file nito at ang location (Explorer, naka-select ang file). Kung folder ang path, buksan ang folder.</summary>
    private void OpenRowbarFile(LotRow row)
    {
        try
        {
            var path = (row.DataPath ?? "").Trim();
            if (path.Length > 0 && File.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });   // location
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });                                    // file
            }
            else if (path.Length > 0 && Directory.Exists(path))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            else
            {
                // wala na ang file: buksan man lang ang folder nito kung nandoon pa
                var dir = path.Length > 0 ? Path.GetDirectoryName(path) : null;
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true });
                    ShowEdit($"The file was not found, so its folder was opened instead: {path}", false);
                }
                else ShowEdit($"File not found: {(path.Length == 0 ? "(no path)" : path)}", false);
            }
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Lot open file", ex);
            ShowEdit("Could not open the file: " + ex.Message, false);
        }
    }

    private void Grid_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var diff = e.GetPosition(null) - _dragStart;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        // magsisimula lang ang drag kapag nasa napiling row ang mouse
        var row = FindParent<DataGridRow>(e.OriginalSource as DependencyObject);
        if (row == null || !row.IsSelected) return;

        var ids = SelectedRows().Select(r => r.Id).ToArray();
        if (ids.Length == 0) return;
        DragDrop.DoDragDrop(LotGrid, new DataObject(DragFormat, ids), DragDropEffects.Move);
    }

    private void Group_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DragFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Group_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string name }) return;
        if (e.Data.GetData(DragFormat) is not string[] ids) return;
        e.Handled = true;

        var set = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        int n = 0;
        foreach (var r in _state.Rows.Where(r => set.Contains(r.Id)))
        {
            r.Group = name;
            n++;
        }
        if (n == 0) return;

        ShowEdit($"{n} lot(s) moved to {name}.", true);
        await AfterEditAsync();
    }

    private static T? FindParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T found) return found;
            child = child is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(child)
                : LogicalTreeHelper.GetParent(child);
        }
        return null;
    }
}
