using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("HeadphoneToggle")]
[assembly: AssemblyProduct("HeadphoneToggle")]
[assembly: AssemblyDescription("One key switches sound between headphones and speakers")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace HeadphoneToggle
{
    static class Program
    {
        const string Help =
            "HeadphoneToggle.exe               install (or open the settings if installed)\n" +
            "HeadphoneToggle.exe --toggle      switch once\n" +
            "HeadphoneToggle.exe --settings    open the settings\n" +
            "HeadphoneToggle.exe --background  run without opening a window\n" +
            "HeadphoneToggle.exe --report FILE write the list of sound outputs to a file\n" +
            "HeadphoneToggle.exe --quit        close the running copy\n" +
            "HeadphoneToggle.exe --uninstall   remove it from this computer";

        [STAThread]
        static int Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            string command = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            string config = Config.DefaultPath;
            try
            {
                // Windows cannot remove a folder that a running program is working in.
                if (command != "--report") Directory.SetCurrentDirectory(Path.GetTempPath());
                switch (command)
                {
                    case "":
                        if (Installer.RunningInstalled) return RunTray(config, true);
                        Installer.Install();
                        return 0;
                    case "--background": return RunTray(config, false);
                    case "--settings": return RunTray(config, true);
                    case "--toggle": return Signals.Send(Signals.Toggle) ? 0 : ToggleOnce(config);
                    case "--quit": return Signals.Send(Signals.Quit) ? 0 : 1;
                    case "--report":
                        if (args.Length < 2) break;
                        using (WindowsAudio audio = new WindowsAudio())
                            File.WriteAllText(args[1], Report.Text(audio, Config.Load(config)));
                        return 0;
                    case "--uninstall":
                        if (args.Length < 2 || args[1] != "--quiet")
                            if (MessageBox.Show("Remove HeadphoneToggle and its settings from this computer?", "HeadphoneToggle",
                                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 1;
                        Installer.Uninstall(config);
                        return 0;
                }
                MessageBox.Show(Help, "HeadphoneToggle");
                return 2;
            }
            catch (Exception e)
            {
                MessageBox.Show(e.Message, "HeadphoneToggle ran into a problem", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 3;
            }
        }

        static int RunTray(string config, bool showSettings)
        {
            bool first;
            using (Mutex mutex = new Mutex(true, @"Local\HeadphoneToggle", out first))
            {
                if (!first)
                {
                    if (showSettings) Signals.Send(Signals.Settings);
                    return 0;
                }
                TrayApp app = new TrayApp(config, showSettings);
                SynchronizationContext ui = SynchronizationContext.Current;
                Signals.Receive(delegate(string signal)
                {
                    ui.Post(delegate
                    {
                        if (signal == Signals.Toggle) app.SwitchNow();
                        else if (signal == Signals.Settings) app.OpenSettings();
                        else app.ExitThread();
                    }, null);
                });
                Application.Run(app);
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        static int ToggleOnce(string config)
        {
            using (WindowsAudio audio = new WindowsAudio())
            using (Popup popup = new Popup())
            {
                Config cfg = Config.Load(config);
                popup.Finished += delegate { Application.ExitThread(); };
                bool ok = Switcher.Run(audio, cfg, popup);
                cfg.Save(config);
                Application.Run();
                return ok ? 0 : 1;
            }
        }

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();
    }
}
