namespace NotchPC.Core.Layout;

/// <summary>Pure placement logic for the notch window (kept free of Win32 so it can be unit-tested).</summary>
public static class NotchLayout
{
    /// <summary>
    /// Picks the monitor named in settings, falling back to the primary one
    /// (and to the first one if Windows reports no primary, e.g. mid-reconfiguration).
    /// </summary>
    public static MonitorDescriptor? SelectMonitor(IReadOnlyList<MonitorDescriptor> monitors, string? preferredDeviceName)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        if (monitors.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(preferredDeviceName))
        {
            foreach (var m in monitors)
            {
                if (string.Equals(m.DeviceName, preferredDeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    return m;
                }
            }
        }

        foreach (var m in monitors)
        {
            if (m.IsPrimary)
            {
                return m;
            }
        }

        return monitors[0];
    }

    /// <summary>
    /// Physical rectangle of a window that is <paramref name="widthDip"/> x <paramref name="heightDip"/> DIPs,
    /// horizontally centred on the monitor and glued to its top edge.
    /// </summary>
    public static ScreenRect TopCenter(MonitorDescriptor monitor, double widthDip, double heightDip)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        var w = (int)Math.Round(widthDip * monitor.Scale);
        var h = (int)Math.Round(heightDip * monitor.Scale);
        var left = monitor.Bounds.Left + ((monitor.Bounds.Width - w) / 2);
        return ScreenRect.FromSize(left, monitor.Bounds.Top, w, h);
    }

    /// <summary>
    /// True when a window covers the whole monitor (borderless fullscreen, F11, video players, games).
    /// A couple of pixels of tolerance covers windows that hang slightly off-screen.
    /// </summary>
    public static bool CoversMonitor(ScreenRect window, ScreenRect monitor, int tolerancePx = 2) =>
        window.Left <= monitor.Left + tolerancePx &&
        window.Top <= monitor.Top + tolerancePx &&
        window.Right >= monitor.Right - tolerancePx &&
        window.Bottom >= monitor.Bottom - tolerancePx;
}
