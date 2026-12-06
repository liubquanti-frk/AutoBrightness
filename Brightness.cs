using System.Management;
using System.Runtime.InteropServices;

namespace AutoBrightness;

/// <summary>Вбудований екран ноутбука — через WMI.</summary>
static class LaptopBrightness
{
    public static bool TrySet(int percent)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            bool any = false;
            foreach (ManagementObject o in searcher.Get())
            {
                using (o)
                {
                    o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)Math.Clamp(percent, 0, 100) });
                    any = true;
                }
            }
            return any;
        }
        catch { return false; }
    }
}

/// <summary>Зовнішні монітори — через DDC/CI (dxva2.dll).</summary>
static class ExternalBrightness
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr lprcMonitor, IntPtr data);

    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc cb, IntPtr data);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint count);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint count, [Out] PHYSICAL_MONITOR[] arr);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] arr);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool SetMonitorBrightness(IntPtr h, uint value);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint cur, out uint max);

    [DllImport("dxva2.dll", SetLastError = true)]
    static extern bool SetVCPFeature(IntPtr h, byte code, uint value);

    const byte VCP_BRIGHTNESS = 0x10;

    /// <summary>Встановлює яскравість на всіх моніторах з DDC/CI. Повертає їх кількість.</summary>
    public static int TrySet(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        var handles = new List<IntPtr>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) => { handles.Add(h); return true; }, IntPtr.Zero);

        int ok = 0;
        foreach (var hMon in handles)
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out uint n) || n == 0) continue;
            var arr = new PHYSICAL_MONITOR[n];
            if (!GetPhysicalMonitorsFromHMONITOR(hMon, n, arr)) continue;
            try
            {
                foreach (var pm in arr)
                    if (SetOne(pm.hPhysicalMonitor, percent)) ok++;
            }
            finally { DestroyPhysicalMonitors(n, arr); }
        }
        return ok;
    }

    static bool SetOne(IntPtr h, int percent)
    {
        try
        {
            if (GetMonitorBrightness(h, out uint min, out uint cur, out uint max) && max > min)
            {
                uint v = (uint)Math.Round(min + (max - min) * percent / 100.0);
                return v == cur || SetMonitorBrightness(h, v);
            }
            // Запасний шлях: напряму VCP-код 0x10
            if (GetVCPFeatureAndVCPFeatureReply(h, VCP_BRIGHTNESS, IntPtr.Zero, out uint c, out uint m) && m > 0)
            {
                uint v = (uint)Math.Round(m * percent / 100.0);
                return v == c || SetVCPFeature(h, VCP_BRIGHTNESS, v);
            }
        }
        catch { }
        return false;
    }
}
