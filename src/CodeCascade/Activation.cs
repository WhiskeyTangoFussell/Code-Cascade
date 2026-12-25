using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CodeCascade;

/// `/activate`: makes this file the current user's screen saver. The installer
/// runs it as the person who started Setup, since an administrator's approval
/// can leave Setup itself running as somebody else.
internal static class Activation
{
    private const uint DefaultWaitSeconds = 600;

    public static unsafe int Run()
    {
        using (var desktop = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
        {
            desktop.SetValue("SCRNSAVE.EXE", Environment.ProcessPath!);
            // Without a wait time Windows never starts a screen saver; keep any the user chose.
            if (!int.TryParse(desktop.GetValue("ScreenSaveTimeOut") as string, out var wait) || wait <= 0)
                Set(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETSCREENSAVETIMEOUT, DefaultWaitSeconds);
        }
        // Also makes Windows re-read the settings now rather than at next sign-in.
        return Set(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETSCREENSAVEACTIVE, 1) ? 0 : 1;

        static bool Set(SYSTEM_PARAMETERS_INFO_ACTION action, uint value) =>
            PInvoke.SystemParametersInfo(action, value, null,
                SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_UPDATEINIFILE | SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE);
    }
}
