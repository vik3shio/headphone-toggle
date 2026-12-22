using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HeadphoneToggle
{
    // Does one switch and says what happened. Used by the tray app and by --toggle.
    public static class Switcher
    {
        public static bool Run(IAudio audio, Config cfg, Popup popup)
        {
            try
            {
                List<OutputDevice> devices = audio.GetOutputs();
                string current = audio.GetDefaultId();
                foreach (OutputDevice d in devices) if (d.Id == current) cfg.Remember(d);
                Decision choice = Decider.Decide(devices, current, cfg);
                if (choice.Target == null)
                {
                    popup.Display(Role.Ignore, choice.Problem, choice.Hint);
                    return false;
                }
                return Select(audio, cfg, popup, choice.Target);
            }
            catch (COMException e) { return Failed(popup, e); }
        }

        public static bool Select(IAudio audio, Config cfg, Popup popup, OutputDevice target)
        {
            try
            {
                audio.SetDefault(target.Id);
                if (audio.GetDefaultId() != target.Id)
                {
                    popup.Display(Role.Ignore, "Windows kept the old output", target.Name);
                    return false;
                }
                cfg.Remember(target);
                Role role = cfg.RoleOf(target);
                popup.Display(role == Role.Ignore ? Role.Speakers : role,
                    role == Role.Headphones ? "Headphones" : role == Role.Speakers ? "Speakers" : target.Name,
                    Describe(audio, target));
                return true;
            }
            catch (COMException e) { return Failed(popup, e); }
        }

        static string Describe(IAudio audio, OutputDevice d)
        {
            string name = Classifier.PlainName(d.Adapter.Length > 0 ? d.Adapter : d.Name);
            int percent;
            bool muted;
            if (!audio.TryGetVolume(d.Id, out percent, out muted)) return name;
            return name + "  \u00b7  " + (muted ? "muted" : "volume " + percent + "%");
        }

        static bool Failed(Popup popup, COMException e)
        {
            popup.Display(Role.Ignore, "Windows refused the switch", "Error 0x" + e.ErrorCode.ToString("X8"));
            return false;
        }
    }

    public sealed class TrayApp : ApplicationContext, ISettingsHost
    {
        readonly WindowsAudio audio = new WindowsAudio();
        readonly Config cfg;
        readonly string configPath;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly HotkeyWindow keys = new HotkeyWindow();
        readonly Popup popup = new Popup();
        readonly SynchronizationContext ui;
        SettingsForm settings;
        Hotkey active;
        DateTime quietUntil = DateTime.UtcNow.AddSeconds(15);

        public TrayApp(string configPath, bool showSettings)
        {
            this.configPath = configPath;
            cfg = Config.Load(configPath);
            ui = SynchronizationContext.Current;

            keys.Pressed += delegate { SwitchNow(); };
            bool keyWorks = StartKey();

            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                BuildMenu(tray.ContextMenuStrip.Items);
                e.Cancel = false;
            };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SwitchNow(); };
            Refresh();
            tray.Visible = true;

            audio.Listen(
                delegate { ui.Post(delegate { Refresh(); }, null); },
                delegate(string id) { ui.Post(delegate { Arrived(id); }, null); });
            SystemEvents.PowerModeChanged += PowerChanged;
            cfg.Save(configPath);

            if (showSettings || !keyWorks) OpenSettings();
            if (!keyWorks) settings.ShowKeyProblem();
            else if (!active.Equals(cfg.Key))
                popup.Display(Role.Ignore, cfg.Key + " is taken by another program", "Use " + active + " for now.");
        }

        // The saved key stays as it is, so it works again once the other program lets go of it.
        bool StartKey()
        {
            active = cfg.Key;
            if (keys.Set(active)) return true;
            active = cfg.Key.Backup;
            return keys.Set(active);
        }

        public Config Config { get { return cfg; } }
        public List<OutputDevice> Devices() { return audio.GetOutputs(); }
        public string CurrentId() { return audio.GetDefaultId(); }
        public void PauseHotkey(bool paused) { if (paused) keys.Clear(); else StartKey(); }
        public bool StartsWithWindows { get { return Installer.StartsWithWindows; } set { Installer.StartsWithWindows = value; } }

        public bool TrySetHotkey(Hotkey key)
        {
            if (!keys.Set(key)) { StartKey(); return false; }
            cfg.Key = active = key;
            cfg.Save(configPath);
            Refresh();
            return true;
        }

        public void RoleChanged() { cfg.Save(configPath); Refresh(false); }

        public void SwitchNow()
        {
            Switcher.Run(audio, cfg, popup);
            cfg.Save(configPath);
            Refresh();
        }

        public void OpenSettings()
        {
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsForm(this);
                using (Bitmap b = Icons.Render(Role.Headphones, 32, Color.FromArgb(40, 90, 200)))
                    settings.Icon = Icon.FromHandle(b.GetHicon());
                settings.Show();
            }
            settings.Activate();
        }

        void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            // Waking up makes every USB device look newly plugged in.
            if (e.Mode == PowerModes.Resume) ui.Post(delegate { quietUntil = DateTime.UtcNow.AddSeconds(15); }, null);
        }

        // Headphones that were just plugged in are the ones to switch to next.
        void Arrived(string id)
        {
            if (DateTime.UtcNow > quietUntil)
                foreach (OutputDevice d in audio.GetOutputs())
                    if (d.Id == id && cfg.RoleOf(d) == Role.Headphones && cfg.Remember(d)) cfg.Save(configPath);
            Refresh();
        }

        void Refresh() { Refresh(true); }

        void Refresh(bool includeSettings)
        {
            string current = audio.GetDefaultId();
            OutputDevice now = null;
            foreach (OutputDevice d in audio.GetOutputs()) if (d.Id == current) now = d;
            if (now != null && cfg.Remember(now)) cfg.Save(configPath);

            Role role = now == null ? Role.Ignore : cfg.RoleOf(now);
            Icon old = tray.Icon;
            int size = SystemInformation.SmallIconSize.Width;
            using (Bitmap b = Icons.Render(now == null ? Role.Ignore : role == Role.Headphones ? role : Role.Speakers,
                size, LightTaskbar() ? Color.FromArgb(30, 30, 30) : Color.White))
                tray.Icon = Icon.FromHandle(b.GetHicon());
            if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }

            string tip = (now == null ? "No sound output" : now.Name) + "\n" + active + " to switch";
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;   // Windows Forms allows 63 characters
            if (includeSettings && settings != null && !settings.IsDisposed) settings.RefreshDevices();
        }

        void BuildMenu(ToolStripItemCollection items)
        {
            while (items.Count > 0) items[0].Dispose();
            ToolStripItem first = items.Add("Switch now  (" + active + ")", null, delegate { SwitchNow(); });
            first.Font = new Font(first.Font, FontStyle.Bold);
            items.Add(new ToolStripSeparator());
            string current = audio.GetDefaultId();
            foreach (OutputDevice dev in audio.GetOutputs())
            {
                OutputDevice d = dev;
                if (!d.Active) continue;
                ToolStripMenuItem item = new ToolStripMenuItem(d.Name.Replace("&", "&&"), null, delegate
                {
                    Switcher.Select(audio, cfg, popup, d);
                    cfg.Save(configPath);
                    Refresh();
                });
                item.Checked = d.Id == current;
                items.Add(item);
            }
            items.Add(new ToolStripSeparator());
            items.Add("Settings...", null, delegate { OpenSettings(); });
            items.Add("Copy device report", null, delegate
            {
                try { Clipboard.SetText(Report.Text(audio, cfg)); }
                catch (ExternalException) { popup.Display(Role.Ignore, "Could not copy", "Another program is using the clipboard."); }
            });
            items.Add("Exit", null, delegate { ExitThread(); });
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.PowerModeChanged -= PowerChanged;
            tray.Visible = false;
            tray.Dispose();
            keys.Clear();
            audio.Dispose();
            base.ExitThreadCore();
        }

        static bool LightTaskbar()
        {
            object v = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            return v is int && (int)v == 1;
        }

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
    }

    public static class Report
    {
        public static string Text(IAudio audio, Config cfg)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            object build = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "?");
            sb.AppendLine("HeadphoneToggle " + Application.ProductVersion + " on Windows build " + build);
            sb.AppendLine("Key: " + cfg.Key);
            string current = audio.GetDefaultId();
            foreach (OutputDevice d in audio.GetOutputs())
                sb.AppendLine((d.Id == current ? "* " : "  ") + cfg.RoleOf(d) + " | " + d.Name + " | " + d.Form
                    + " | " + d.Bus + " | " + (d.Active ? "active" : "unplugged") + " | " + d.Id);
            return sb.ToString();
        }
    }

    sealed class HotkeyWindow : NativeWindow
    {
        const int WmHotkey = 0x312;
        bool registered;
        public event EventHandler Pressed;

        public HotkeyWindow() { CreateHandle(new CreateParams()); }

        public bool Set(Hotkey key)
        {
            Clear();
            registered = RegisterHotKey(Handle, 1, key.Mods | Hotkey.ModNoRepeat, (uint)key.Key);
            return registered;
        }

        public void Clear()
        {
            if (registered) UnregisterHotKey(Handle, 1);
            registered = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey && Pressed != null) Pressed(this, EventArgs.Empty);
            base.WndProc(ref m);
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterHotKey(IntPtr window, int id, uint mods, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
