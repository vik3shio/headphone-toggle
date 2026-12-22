using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HeadphoneToggle
{
    // Installs for the current user only. No administrator rights are needed.
    public static class Installer
    {
        const string App = "HeadphoneToggle";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + App;

        public static string Folder
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", App);
            }
        }
        public static string Exe { get { return Path.Combine(Folder, App + ".exe"); } }
        static string Shortcut
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), App + ".lnk"); }
        }

        public static bool RunningInstalled
        {
            get { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Exe, StringComparison.OrdinalIgnoreCase); }
        }

        public static bool StartsWithWindows
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(App) != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(App, "\"" + Exe + "\" --background");
                    else k.DeleteValue(App, false);
                }
            }
        }

        public static void Install()
        {
            bool update = File.Exists(Exe);
            Signals.Send(Signals.Quit);
            Directory.CreateDirectory(Folder);
            byte[] program = File.ReadAllBytes(Application.ExecutablePath);
            for (int attempt = 0; ; attempt++)
            {
                // The running copy needs a moment to close before its file can be replaced.
                try { File.WriteAllBytes(Exe, program); break; }
                catch (IOException) { if (attempt == 40) throw; Thread.Sleep(150); }
            }
            CreateShortcut();
            if (!update) StartsWithWindows = true;   // an update keeps whatever the user chose
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", App);
                k.SetValue("DisplayVersion", Application.ProductVersion);
                k.SetValue("DisplayIcon", Exe);
                k.SetValue("Publisher", "vik3shio");
                k.SetValue("InstallLocation", Folder);
                k.SetValue("UninstallString", "\"" + Exe + "\" --uninstall");
                k.SetValue("NoModify", 1);
                k.SetValue("NoRepair", 1);
            }
            Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = false, WorkingDirectory = Folder });
        }

        public static void Uninstall(string configPath)
        {
            Signals.Send(Signals.Quit);
            StartsWithWindows = false;
            File.Delete(Shortcut);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            string settings = Path.GetDirectoryName(configPath);
            if (File.Exists(configPath)) File.Delete(configPath);
            if (Directory.Exists(settings) && Directory.GetFileSystemEntries(settings).Length == 0) Directory.Delete(settings);
            if (!File.Exists(Exe)) return;
            // A running program cannot delete itself, but it can be moved. Windows clears the temp folder later.
            string aside = Path.Combine(Path.GetTempPath(), App + "-removed-" + Guid.NewGuid().ToString("N") + ".exe");
            for (int attempt = 0; ; attempt++)
            {
                try { File.Move(Exe, aside); break; }
                catch (IOException) { if (attempt == 40) throw; Thread.Sleep(150); }
            }
            // The copy that is closing can hold the folder for a moment.
            for (int attempt = 0; attempt < 40; attempt++)
            {
                try
                {
                    if (Directory.GetFileSystemEntries(Folder).Length == 0) Directory.Delete(Folder);
                    return;
                }
                catch (IOException) { Thread.Sleep(150); }
            }
        }

        static void CreateShortcut()
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return;
            object shell = Activator.CreateInstance(type);
            object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Shortcut });
            Type t = link.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Exe });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Folder });
            t.InvokeMember("Description", BindingFlags.SetProperty, null, link,
                new object[] { "Switch sound between headphones and speakers" });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }

    // Lets a second copy talk to the one that is already running.
    public static class Signals
    {
        public const string Toggle = "toggle", Settings = "settings", Quit = "quit";
        static readonly string[] All = { Toggle, Settings, Quit };

        static string Name(string signal) { return @"Local\HeadphoneToggle-" + signal; }

        public static bool Send(string signal)
        {
            EventWaitHandle h;
            if (!EventWaitHandle.TryOpenExisting(Name(signal), out h)) return false;
            using (h) return h.Set();
        }

        public static void Receive(Action<string> received)
        {
            WaitHandle[] handles = new WaitHandle[All.Length];
            for (int i = 0; i < All.Length; i++)
                handles[i] = new EventWaitHandle(false, EventResetMode.AutoReset, Name(All[i]));
            Thread t = new Thread(delegate() { while (true) received(All[WaitHandle.WaitAny(handles)]); });
            t.IsBackground = true;
            t.Start();
        }
    }
}
