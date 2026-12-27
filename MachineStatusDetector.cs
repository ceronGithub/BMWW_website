using System.IO;

namespace BMWW;

/// <summary>Ano ang nadetect sa isang scan (para sa auto-focus at auto correl ng MainWindow).</summary>
public class DetectorEvent
{
    public bool NewMaster { get; set; }
    public bool NewCalibration { get; set; }
    public bool NewMasterUnit { get; set; }

    /// <summary>Petsa ng pinakabagong nadetect na Master / Calibration record (para sa auto correl).</summary>
    public DateTime? NewMasterDate { get; set; }
    public DateTime? NewCalibrationDate { get; set; }
    public bool StatusChanged { get; set; }
    public MachineStatusData Status { get; set; } = new();
    /// <summary>S4-06a: shift key (yyyy-MM-dd|Morning) na dapat nang patakbuhin ang auto Master / Calibration Repeatability (Lunes; kumpleto na ang Master at Calibration).</summary>
    public string? RepeatShiftKey { get; set; }
    public bool Any => NewMaster || NewCalibration || NewMasterUnit || RepeatShiftKey != null;
}

/// <summary>
/// Sec 4.2 - machine_status_detector (built-in sa app; ang machine_status_detector.bat ay ang taga-bukas ng app
/// kapag naka-close). Tuloy-tuloy na binabantayan ang Data source 1 at Data source 4:
///   bagong Master        -> i-evaluate ang status (4.1) at ipaalam sa app (auto focus + auto Master correl)
///   bagong Calibration   -> ipaalam sa app (auto focus + auto Calibration correl)
///   5 bagong run sa DS4  -> master unit (Sec 5) at ipaalam sa app
/// Mabigat ang pagbabasa ng CSV, kaya ang fingerprint ng folder (bilang + huling na-modify) muna ang tinitingnan.
/// </summary>
public sealed class MachineStatusDetector : IDisposable
{
    private const int IntervalMs = 3_000;      // 3 segundo (dati 5): mas mabilis lumabas sa Dashboard ang bagong measurement

    private AppSettings _settings = new();
    private Timer? _timer;
    private Timer? _ongoingTimer;               // Sheet 3 (CT356, FD357): hiwalay na bantay sa ongoing, hindi naaantala ng mabigat na Evaluate
    private int _ongoingRunning;
    private string _alarm = "";                 // title ng window na naghihintay ng user input (blangko = wala)
    private volatile string _maintWindow = "";  // Sheet 5: bukas na maintenance window (blangko = wala)
    private bool _machineRunning;               // S6-06: naka-enable ang Stop button ng Production Mode
    private const int OngoingIntervalMs = 1_000;     // BG541: mas mabilis (dati 2 segundo)
    private int _running;                       // 1 = may tumatakbong scan
    private volatile bool _force = true;        // unang scan, o nagbago ang settings
    private string _fp1 = "", _fp4 = "";
    private bool _serverPending;

    /// <summary>Tinatawag sa background thread. Ang tumatanggap ang magpapasa sa UI thread.</summary>
    public event Action<DetectorEvent>? Detected;

    /// <summary>Nagbago ang ongoing measurement (None = tapos na). Tinatawag sa background thread.</summary>
    public event Action<MeasureKind>? OngoingChanged;
    private MeasureKind _ongoing = MeasureKind.None;
    private DateTime _ongoingSince = DateTime.Now;
    private DateTime _lastDataActive = DateTime.MinValue;     // huling beses na may aktibong sulat ang file ng measurement
    private const int OngoingRunningHoldMinutes = 20;
    private static bool HoldsWhileRunning(MeasureKind k) =>
        k == MeasureKind.Master || k == MeasureKind.Calibration || k == MeasureKind.MasterOrCalibration || k == MeasureKind.MasterUnit;

    public void Start(AppSettings s)
    {
        _settings = s;
        _force = true;
        _timer?.Dispose();
        _timer = new Timer(_ => Scan(), null, 1500, IntervalMs);
        _ongoingTimer?.Dispose();
        _ongoingTimer = new Timer(_ => ScanOngoing(), null, 1000, OngoingIntervalMs);
    }

    /// <summary>Pagkatapos mag-save ng settings (halimbawa nagbago ang manual under-maint o ang path).</summary>
    public void UpdateSettings(AppSettings s)
    {
        _settings = s;
        _force = true;
        _fp1 = _fp4 = "";
    }

    public void Dispose() { _timer?.Dispose(); _timer = null; _ongoingTimer?.Dispose(); _ongoingTimer = null; }

    private static string Fingerprint(string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return "";
            int count = 0;
            long newest = 0;
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*.csv"))
            {
                count++;
                var t = f.LastWriteTimeUtc.Ticks;
                if (t > newest) newest = t;
            }
            return count + "|" + newest;
        }
        catch { return ""; }
    }

    /// <summary>
    /// ONGOING MEASUREMENT: sinusuri kada 2 segundo, kahit walang bagong file (para malaman din kapag tapos na), at kahit may tumatakbong Scan.
    /// Dati kasama ito sa Scan: kapag natagalan ang pagbasa ng mga record (malaking file / network), humihinto ang heartbeat at nawawala ang
    /// indication sa Dashboard (stale na ang ongoing.json). Magaan lang ito: tumitingin sa oras ng mga file at sa dulo ng Master file.
    /// </summary>
    private void ScanOngoing()
    {
        if (Interlocked.Exchange(ref _ongoingRunning, 1) == 1) return;
        try
        {
            var s = _settings;
            if (string.IsNullOrWhiteSpace(s.SavingPath)) return;

            // ALARM: may bukas na window (Settings > Alarm) na naghihintay ng user input? Hiwalay sa kind: kahit tumigil ang pagsulat ng
            // machine sa file habang naghihintay, tuloy ang heartbeat habang may alarm.
            string alarm = "";
            try { alarm = UserInputProbe.Find(s.AlarmWindows); }
            catch (Exception ex) { ErrorTrap.Log("Alarm window", ex); }
            bool alarmChanged = !string.Equals(alarm, _alarm, StringComparison.Ordinal);
            _alarm = alarm;
            try
            {
                var maint = UserInputProbe.Find(s.AutoMaintWindows);
                if (maint != _maintWindow) { _maintWindow = maint; _force = true; }     // i-update agad ang status
            }
            catch (Exception ex) { ErrorTrap.Log("Auto maintenance", ex); }
            try { _autoCapture.Run(s, _ongoing); }                 // una ang capture bago pindutin ng Auto continue
            catch (Exception ex) { ErrorTrap.Log("Auto capture", ex); }
            _sliderImages.Run(s);                        // Fix sheet C18: auto capture ng pangit na slider image
            try { AutoContinue(s); }
            catch (Exception ex) { ErrorTrap.Log("Auto continue", ex); }
            try { AutoLot(s); }
            catch (Exception ex) { ErrorTrap.Log("Auto lot tracking", ex); }

            // S6-06: tumatakbo na ba ang machine (Stop button ng Production Mode)? Mas maaga ito kaysa sa unang sulat ng CSV.
            bool running = false;
            try { running = UserInputProbe.IsMachineRunning(); }
            catch (Exception ex) { ErrorTrap.Log("Running probe", ex); }
            bool runningChanged = running != _machineRunning;
            _machineRunning = running;

            var kind = OngoingProbe.Detect(s);
            // Sheet 4 #1: habang may alarm window at ongoing na ang Master / Calibration / Master Unit / Lot,
            // huminto man ang sulat sa CSV (naghihintay ng user), HINDI nawawala ang ONGOING MEASUREMENT (BMWW overlay at Dashboard).
            // Nawawala lang ito kapag wala nang alarm at tapos na talaga ang measurement.
            if (kind == MeasureKind.None && _ongoing != MeasureKind.None && alarm.Length > 0) kind = _ongoing;
            // Sheet 4 #1 (dagdag): kahit hindi nasa listahan ng Alarm ang window na lumabas, o tahimik ang CSV nang higit sa 75 segundo
            // habang naghihintay ng user, hawak pa rin ang ongoing hangga't tumatakbo ang machine (enabled ang Stop ng Production Mode).
            // Hanggang OngoingRunningHoldMinutes lang mula sa huling sulat ng file, para hindi ma-stuck kapag nagkamali ang probe.
            if (kind != MeasureKind.None) _lastDataActive = DateTime.Now;
            else if (_ongoing != MeasureKind.None && running && HoldsWhileRunning(_ongoing) &&
                     (DateTime.Now - _lastDataActive).TotalMinutes < OngoingRunningHoldMinutes)
                kind = _ongoing;
            bool ongoingChanged = kind != _ongoing;
            if (ongoingChanged) { _ongoing = kind; _ongoingSince = DateTime.Now; }
            LotTracker.MachineBusy = running || alarm.Length > 0;
            LotTracker.AlarmOpen = alarm.Length > 0;

            if (ongoingChanged || alarmChanged || runningChanged || running || alarm.Length > 0 || kind != MeasureKind.None)         // heartbeat habang ongoing, para makita ng Dashboard
            {
                try { OngoingStore.Save(s, kind, _ongoingSince, alarm, running); }
                catch (Exception ex) { ErrorTrap.Log("Ongoing file", ex); }
            }
            if (ongoingChanged) OngoingChanged?.Invoke(kind);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Ongoing scan", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _ongoingRunning, 0);
        }
    }

    // ---------- Sheet 4 #4: AUTO CONTINUE ----------

    /// <summary>Ilang segundo muna bago pindutin ang button (para makita ang window at may pagkakataon pang pigilan).</summary>
    private const int AutoContinueDelaySeconds = 3;
    private const int AutoContinueMaxTries = 3;
    private readonly AutoCapture _autoCapture = new();
    private readonly SliderImageWatcher _sliderImages = new();
    private readonly Dictionary<IntPtr, (DateTime First, DateTime LastTry, int Tries)> _autoSeen = new();

    /// <summary>
    /// Window na nasa Settings > Auto continue (blangko = OFF) at may button na tugma: pagkalipas ng AutoContinueDelaySeconds, pipindutin
    /// (hanggang AutoContinueMaxTries, may 3 segundong pagitan). Ang window na nawala na ay tinatanggal sa listahan.
    /// </summary>
    private void AutoContinue(AppSettings s)
    {
        var wins = UserInputProbe.FindAutoContinue(s.AutoContinueWindows, s.AutoContinueButtons);
        var now = DateTime.Now;
        foreach (var gone in _autoSeen.Keys.Where(k => !wins.Any(w => w.Window == k)).ToList()) _autoSeen.Remove(gone);
        foreach (var (win, title, btn) in wins)
        {
            if (!_autoSeen.TryGetValue(win, out var st)) { _autoSeen[win] = (now, DateTime.MinValue, 0); continue; }
            if ((now - st.First).TotalSeconds < AutoContinueDelaySeconds) continue;
            if (st.Tries >= AutoContinueMaxTries || (now - st.LastTry).TotalSeconds < AutoContinueDelaySeconds) continue;
            UserInputProbe.Click(btn);
            _autoSeen[win] = (st.First, now, st.Tries + 1);
            ErrorTrap.Log("Auto continue", new Exception("Pressed the button on: " + title + " (try " + (st.Tries + 1) + ")"));
        }
    }

    // ---------- AUTO LOT TRACKING ----------

    /// <summary>Lumabas ang window ng Settings > Auto lot tracking. Isang beses kada window. Tinatawag sa background thread; ang tumatanggap ang magpapasa sa UI thread.</summary>
    public event Action<AutoLotRequest>? AutoLotRequested;
    private readonly HashSet<IntPtr> _autoLotSeen = new();

    /// <summary>Bagong window na tugma sa Settings > Auto lot tracking (blangko = OFF): ipaalam nang isang beses. Ang window na nawala na ay tinatanggal sa listahan.</summary>
    private void AutoLot(AppSettings s)
    {
        var wins = UserInputProbe.FindAutoLot(s.AutoLotWindows, s.AutoLotButtons);
        _autoLotSeen.RemoveWhere(k => !wins.Any(w => w.Window == k));
        foreach (var (win, title, btn) in wins)
        {
            if (!_autoLotSeen.Add(win)) continue;
            AutoLotRequested?.Invoke(new AutoLotRequest(win, title, btn));
        }
    }

    private void Scan()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            var s = _settings;
            if (string.IsNullOrWhiteSpace(s.SavingPath)) return;

            // master_unit subfolder: ginagawa agad sa Saving path at Server path (Sender folder), hindi na hinihintay ang unang result
            Mirror.EnsureFolders(s, MasterUnitConfig.Folder);

            // Sec 1.4: kung hindi umabot sa server dati, ikopya na ngayon
            if (_serverPending)
            {
                Mirror.Resync(s, MachineStatusStore.Folder, MasterUnitConfig.Folder);
                var dir = Mirror.ServerDir(s, MachineStatusStore.Folder);
                _serverPending = dir != null && !Directory.Exists(dir);
            }

            var ds1 = (s.DataSource1 ?? "").Trim();
            var ds4 = (s.DataSource4 ?? "").Trim();
            var fp1 = Fingerprint(ds1);
            var fp4 = Fingerprint(ds4);
            // ONGOING MEASUREMENT: nasa ScanOngoing na (hiwalay na timer), para hindi maantala ng mabigat na pagbasa ng mga record sa ibaba

            bool force = _force;
            if (!force && fp1 == _fp1 && fp4 == _fp4)
            {
                // Master unit: ang INCOMPLETE ay nakabatay sa oras, kaya sinusuri kahit walang bagong file
                if (fp4.Length > 0 && DateTime.Now - _lastUnitCheck >= UnitCheckEvery) CheckMasterUnit(s);
                return;
            }

            _force = false;
            _fp1 = fp1;
            _fp4 = fp4;

            var ev = Evaluate(s, ds1, fp1.Length > 0, fp4.Length > 0);
            if (ev.Any || ev.StatusChanged) Detected?.Invoke(ev);
        }
        catch (Exception ex)
        {
            ErrorTrap.Log("Machine status detector", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _running, 0);
        }
    }

    private static readonly TimeSpan UnitCheckEvery = TimeSpan.FromSeconds(30);
    private DateTime _lastUnitCheck = DateTime.MinValue;

    private void CheckMasterUnit(AppSettings s)
    {
        _lastUnitCheck = DateTime.Now;
        var status = MachineStatusStore.Load(s);
        var outcome = MasterUnitProcessor.Process(s, status.CalibrationAllowsMasterUnit);
        MasterUnitProcessor.WriteProgress(s);
        if (outcome.Computed) Detected?.Invoke(new DetectorEvent { Status = status, NewMasterUnit = true });
    }

    private DetectorEvent Evaluate(AppSettings s, string ds1, bool hasDs1, bool hasDs4)
    {
        var status = MachineStatusStore.Load(s);
        bool firstRun = !MachineStatusStore.Exists(s);
        var before = (status.State, status.Reason);
        var ev = new DetectorEvent { Status = status };

        var shifts = s.Shifts ?? new ShiftTimes();
        var today = DateTime.Today;
        var currentKey = ShiftClock.KeyNow(shifts);

        if (hasDs1)
        {
            // --- Master: bago = mas bago kaysa huling na-evaluate (unang takbo: ang mga nasa current shift lang) ---
            try
            {
                var list = MasterAnalysis.ListRecords(ds1, today.AddDays(-1), today, MasterAnalysis.ShiftAll, shifts, null);
                var fresh = list.Options
                    .Where(o => o.Status.Length > 0)
                    .Where(o => status.LastMasterDate.HasValue
                        ? o.Date > status.LastMasterDate.Value
                        : ShiftAssigner.Assign(o.Date, shifts).Key == currentKey)
                    .OrderBy(o => o.Date).ToList();

                foreach (var o in fresh)
                    MachineStatusRules.ApplyMaster(status, o.Date, o.Status, ShiftAssigner.Assign(o.Date, shifts));
                if (fresh.Count > 0) { ev.NewMaster = true; ev.NewMasterDate = fresh.Max(o => o.Date); }
            }
            catch (MasterError) { /* walang Master record pa */ }
            catch (Exception ex) { ErrorTrap.Log("Detector: Master", ex); }

            // --- Calibration ---
            try
            {
                var list = CalibrationAnalysis.ListRecords(ds1, today.AddDays(-1), today, MasterAnalysis.ShiftAll, shifts, null);
                var newest = list.Options.OrderByDescending(o => o.Date).First();
                if (!status.LastCalibrationDate.HasValue || newest.Date > status.LastCalibrationDate.Value)
                {
                    status.LastCalibrationDate = newest.Date;
                    ev.NewCalibration = true;
                    ev.NewCalibrationDate = newest.Date;
                }
                // 5.1/5.2: ang pinakabagong Calibration ay PASS
                status.LastCalibrationPass = newest.Status == "PASS";
                // Daily Check (Before lang) ay hindi kumpletong calibration: hindi ito ang batayan ng Master unit (5.2)
                var newestFull = list.Options.Where(o => o.Source == ActualSource.After).OrderByDescending(o => o.Date).FirstOrDefault();
                if (newestFull != null) { status.LastFullCalibrationPass = newestFull.Status == "PASS"; status.LastFullCalibrationSeen = true; }
                else status.LastFullCalibrationSeen = false;       // walang buong Calibration ngayon / kahapon: hindi hinaharang ang Master unit
            }
            catch (CalibrationError) { status.LastFullCalibrationSeen = false; /* walang Calibration record ngayon / kahapon: hindi hinaharang ang Master unit */ }
            catch (Exception ex) { ErrorTrap.Log("Detector: Calibration", ex); }

            // --- S4-06a: Lunes, kumpleto na ang Master at Calibration ng shift -> auto Master / Calibration Repeatability ---
            ev.RepeatShiftKey = AutoRepeatability.Due(s, shifts, ds1);
        }

        // --- Master unit (Data source 4) ---
        if (hasDs4)
        {
            try
            {
                _lastUnitCheck = DateTime.Now;
                var outcome = MasterUnitProcessor.Process(s, status.CalibrationAllowsMasterUnit);
                if (outcome.Computed) ev.NewMasterUnit = true;
                MasterUnitProcessor.WriteProgress(s);       // progress bar ng machine card sa Dashboard
            }
            catch (Exception ex) { ErrorTrap.Log("Detector: Master unit", ex); }
        }

        status.MaintWindow = _maintWindow;
        MachineStatusRules.Resolve(status, s.ManualUnderMaint, s.ManualMaintReason, s.ManualMaintSince);
        ev.StatusChanged = before.State != status.State || before.Reason != status.Reason || firstRun;

        var res = MachineStatusStore.Save(s, status);
        if (!res.ServerOk) _serverPending = true;
        if (ev.StatusChanged) MachineStatusStore.Log(s, status);
        return ev;
    }
}
