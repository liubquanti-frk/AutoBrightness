namespace AutoBrightness;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, @"Local\AutoBrightness.SingleInstance", out bool first);
        if (!first) return; // вже запущено

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }
}
