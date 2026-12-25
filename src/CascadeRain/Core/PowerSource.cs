using Windows.Win32;

namespace CascadeRain;

public static class PowerSource
{
    /// True only when Windows says the PC is unplugged; desktops and unknown
    /// states count as plugged in. Cheap enough to poll.
    public static bool OnBattery =>
        PInvoke.GetSystemPowerStatus(out var status) && status.ACLineStatus == 0;
}
