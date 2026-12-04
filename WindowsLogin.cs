using System.Runtime.InteropServices;

namespace Dashboard;

/// <summary>
/// Sinusuri kung tama ang Windows (SINET) password ng kasalukuyang user ng PC. Walang sine-save kahit saan:
/// ang Windows mismo ang nagbe-verify (LogonUser). Ginagamit ng Games.
/// </summary>
public static class WindowsLogin
{
    private const int LogonInteractive = 2, LogonNetwork = 3, ProviderDefault = 0;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LogonUser(string user, string domain, string password, int logonType, int provider, out IntPtr token);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>True kung tama ang password ng user na naka-login ngayon (domain o local account).</summary>
    public static bool Check(string password)
    {
        if (string.IsNullOrEmpty(password)) return false;
        var user = Environment.UserName;
        var domain = Environment.UserDomainName;
        // Interactive muna (gumagana pati cached login kapag offline ang domain); kung hindi, Network.
        return TryLogon(user, domain, password, LogonInteractive) || TryLogon(user, domain, password, LogonNetwork);
    }

    private static bool TryLogon(string user, string domain, string password, int type)
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            return LogonUser(user, domain, password, type, ProviderDefault, out token);
        }
        catch (Exception ex)
        {
            DashLog.Error("Windows login check", ex);
            return false;
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }
}
