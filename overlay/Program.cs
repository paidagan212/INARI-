using System.Threading;

namespace InariHomeMenu;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "Local\\InariHomeMenuSingleton", out bool created);
        if (!created) return;
        ApplicationConfiguration.Initialize();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var form = new MainForm();
        Application.Run(form);
        GC.KeepAlive(mutex);
    }
}
