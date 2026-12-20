using Velopack;

namespace Poe2BuildSync;

public static class Program
{
    /// <summary>Signalled by a second launch so the running instance can show its window.</summary>
    public static EventWaitHandle? ShowSignal { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        // Must run first: handles install/update/uninstall hooks launched by Velopack.
        VelopackApp.Build().Run();

        // One instance only: the app lives in the tray, so launching it again just reopens the window.
        using var mutex = new Mutex(true, "Poe2BuildSync.SingleInstance", out var isFirst);
        ShowSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Poe2BuildSync.Show");
        if (!isFirst)
        {
            ShowSignal.Set();
            return;
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
