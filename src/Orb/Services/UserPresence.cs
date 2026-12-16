using Orb.Native;

namespace Orb.Services;

internal static class UserPresence
{
    private const int AwaySeconds = 180;
    private const int PresentSeconds = 60;

    public static bool IsAway() => !IsFullscreen() && IdleSeconds() > AwaySeconds;

    public static bool IsPresent() => !IsFullscreen() && IdleSeconds() < PresentSeconds;

    private static bool IsFullscreen() => Shell32.SHQueryUserNotificationState(out var state) == 0 && state is Shell32.QUNS_BUSY or Shell32.QUNS_RUNNING_D3D_FULL_SCREEN or Shell32.QUNS_PRESENTATION_MODE;

    private static double IdleSeconds()
    {
        var info = new LASTINPUTINFO { cbSize = 8 };
        return User32.GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.dwTime) / 1000.0 : 0;
    }
}
