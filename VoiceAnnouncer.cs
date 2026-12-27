using System.Media;
using System.Threading;

namespace BMWW;

/// <summary>
/// Tunog + boses (Windows SAPI, walang dagdag na package). Ginagamit ng BMWW (PASS / FAIL ng Master at Calibration)
/// at ng Dashboard (tapos na ang measurement; naka-link ang file). Sunod-sunod ang pagsasalita sa background thread,
/// kaya hindi naghihintay ang window. Kapag walang voice ang Windows, tunog lang ang maririnig.
/// </summary>
public static class VoiceAnnouncer
{
    private static readonly object Gate = new();
    private static readonly Queue<(SystemSound Sound, string Text)> Pending = new();
    private static bool _working;

    /// <summary>Settings > Sound at voice. Parehong ON by default.</summary>
    public static volatile bool SoundOn = true, VoiceOn = true;

    /// <summary>"Master passed." / "Calibration failed." / "... warning." Ibang status = walang tunog.</summary>
    public static void Result(string kind, string status)
    {
        switch ((status ?? "").Trim().ToUpperInvariant())
        {
            case "PASS": Say(SystemSounds.Asterisk, kind + " passed."); break;
            case "FAIL": Say(SystemSounds.Hand, kind + " failed."); break;
            case "WARNING": Say(SystemSounds.Exclamation, kind + " result is warning."); break;
        }
    }

    public static void Say(SystemSound sound, string text)
    {
        if (!SoundOn && !VoiceOn) return;
        lock (Gate)
        {
            Pending.Enqueue((sound, text));
            if (_working) return;
            _working = true;
        }
        var t = new Thread(Work) { IsBackground = true, Name = "VoiceAnnouncer" };
        t.SetApartmentState(ApartmentState.STA);      // kailangan ng SAPI (COM)
        t.Start();
    }

    private static void Work()
    {
        dynamic? voice = null;
        try
        {
            var type = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (type != null) voice = Activator.CreateInstance(type);
        }
        catch { /* walang voice: tunog lang */ }

        while (true)
        {
            (SystemSound Sound, string Text) next;
            lock (Gate)
            {
                if (Pending.Count == 0) { _working = false; return; }
                next = Pending.Dequeue();
            }
            try
            {
                if (SoundOn) { next.Sound.Play(); Thread.Sleep(900); }     // para hindi magsabay ang tunog at boses
                if (VoiceOn) voice?.Speak(next.Text);              // hinihintay matapos bago ang susunod
            }
            catch { /* hindi dapat masira ang app dahil sa tunog */ }
        }
    }
}
