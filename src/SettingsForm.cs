using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HeadphoneToggle
{
    public interface ISettingsHost
    {
        Config Config { get; }
        List<OutputDevice> Devices();
        string CurrentId();
        bool TrySetHotkey(Hotkey key);
        void PauseHotkey(bool paused);
        void RoleChanged();
        void SwitchNow();
        bool StartsWithWindows { get; set; }
    }

    // Every change applies at once, so there is nothing to save.
    public sealed class SettingsForm : Form
    {
        readonly ISettingsHost host;
        readonly KeyBox keyBox = new KeyBox();
        readonly Label keyHint = new Label();
        readonly TableLayoutPanel deviceTable = new TableLayoutPanel();
        readonly float scale;
        static readonly Color Muted = Color.FromArgb(96, 96, 96), Bad = Color.FromArgb(178, 34, 34);

        public SettingsForm(ISettingsHost host)
        {
            this.host = host;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Text = "HeadphoneToggle";
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.White;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel page = new TableLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
                Padding = new Padding(S(22), S(18), S(22), S(18))
            };
            page.Controls.Add(Heading("Switch key"));

            keyBox.Width = S(190);
            keyBox.Value = host.Config.Key;
            keyBox.Margin = new Padding(S(3), S(4), S(3), S(4));
            keyBox.Picked += delegate(Hotkey k) { KeyPicked(k); };
            keyBox.Enter += delegate { host.PauseHotkey(true); Hint("Press the key you want.", Muted); };
            keyBox.Leave += delegate { host.PauseHotkey(false); };
            page.Controls.Add(keyBox);
            keyHint.AutoSize = true;
            keyHint.MaximumSize = new Size(S(470), 0);
            keyHint.Margin = new Padding(S(3), 0, S(3), S(18));
            page.Controls.Add(keyHint);

            page.Controls.Add(Heading("Your sound outputs"));
            page.Controls.Add(new Label
            {
                AutoSize = true, ForeColor = Muted, MaximumSize = new Size(S(470), 0),
                Margin = new Padding(S(3), 0, S(3), S(8)),
                Text = "The key switches between Headphones and Speakers. If something is labelled wrong, change it here."
            });
            deviceTable.AutoSize = true;
            deviceTable.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            deviceTable.ColumnCount = 2;
            deviceTable.Margin = new Padding(0, 0, 0, S(14));
            page.Controls.Add(deviceTable);

            CheckBox startup = new CheckBox
            {
                Text = "Start with Windows", AutoSize = true, Checked = host.StartsWithWindows,
                Margin = new Padding(S(6), S(2), S(3), S(16))
            };
            startup.CheckedChanged += delegate { host.StartsWithWindows = startup.Checked; };
            page.Controls.Add(startup);

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right,
                Margin = new Padding(0)
            };
            Button done = MakeButton("Done"), test = MakeButton("Switch now");
            done.Click += delegate { Close(); };
            test.Click += delegate { host.SwitchNow(); };
            buttons.Controls.Add(done);
            buttons.Controls.Add(test);
            page.Controls.Add(buttons);
            Controls.Add(page);
            AcceptButton = done;
            ActiveControl = done;

            Hint("Click the box and press a different key to change it.", Muted);
            RefreshDevices();
        }

        // The hotkey must come back even if the window closes while the box is waiting for a key.
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            host.PauseHotkey(false);
            base.OnFormClosed(e);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            if (keyBox.Focused) ActiveControl = null;
            host.PauseHotkey(false);
            base.OnDeactivate(e);
        }

        void KeyPicked(Hotkey k)
        {
            if (!k.IsSafe)
            {
                Hint(k + " is needed for typing. Hold Ctrl or Alt with it, or pick a function key.", Bad);
                return;
            }
            if (!host.TrySetHotkey(k))
            {
                keyBox.Value = host.Config.Key;
                Hint(k + " is already taken by another program. Try a different key.", Bad);
                return;
            }
            keyBox.Value = k;
            Hint("Done. " + k + " now switches your sound.", Color.FromArgb(16, 110, 60));
        }

        void Hint(string text, Color color) { keyHint.Text = text; keyHint.ForeColor = color; }

        public void ShowKeyProblem()
        {
            Hint("The key is taken by another program. Click the box and press a different one.", Bad);
        }

        public void RefreshDevices()
        {
            foreach (Control c in deviceTable.Controls) if (c is ComboBox && ((ComboBox)c).DroppedDown) return;
            deviceTable.SuspendLayout();
            while (deviceTable.Controls.Count > 0) deviceTable.Controls[0].Dispose();
            deviceTable.RowStyles.Clear();
            string current = host.CurrentId();
            List<OutputDevice> devices = host.Devices();
            devices.Sort(delegate(OutputDevice a, OutputDevice b)
            {
                return a.Active != b.Active ? (a.Active ? -1 : 1) : string.CompareOrdinal(a.Name, b.Name);
            });
            foreach (OutputDevice dev in devices)
            {
                OutputDevice d = dev;
                string state = d.Id == current ? "Playing here now" : d.Active ? "Connected" : "Not plugged in";
                Label name = new Label
                {
                    Text = d.Name + Environment.NewLine + state, AutoSize = false, Size = new Size(S(330), S(38)),
                    ForeColor = d.Active ? Color.Black : Muted, AutoEllipsis = true, UseMnemonic = false,
                    Margin = new Padding(S(3), S(2), S(6), S(4))
                };
                ComboBox box = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList, Width = S(130), AccessibleName = d.Name,
                    Margin = new Padding(S(3), S(7), S(3), S(4))
                };
                box.Items.AddRange(new object[] { "Not used", "Headphones", "Speakers" });
                box.SelectedIndex = (int)host.Config.RoleOf(d);
                box.SelectedIndexChanged += delegate
                {
                    host.Config.SetRole(d, (Role)box.SelectedIndex);
                    host.RoleChanged();
                };
                deviceTable.Controls.Add(name);
                deviceTable.Controls.Add(box);
            }
            if (devices.Count == 0)
                deviceTable.Controls.Add(new Label { AutoSize = true, Text = "Windows reports no sound outputs.", ForeColor = Bad });
            deviceTable.ResumeLayout();
        }

        Label Heading(string text)
        {
            return new Label
            {
                Text = text, AutoSize = true, Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                Margin = new Padding(S(3), 0, S(3), S(3))
            };
        }

        Button MakeButton(string text)
        {
            return new Button
            {
                Text = text, Size = new Size(S(110), S(32)), FlatStyle = FlatStyle.System,
                Margin = new Padding(S(8), 0, S(3), 0)
            };
        }

        int S(int px) { return (int)Math.Round(px * scale); }
    }

    // Shows a key and records the next one pressed.
    public sealed class KeyBox : TextBox
    {
        public event Action<Hotkey> Picked;

        public KeyBox()
        {
            ReadOnly = true;
            TextAlign = HorizontalAlignment.Center;
            BackColor = Color.FromArgb(244, 246, 249);
            Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            Cursor = Cursors.Hand;
            ShortcutsEnabled = false;
            AccessibleName = "Switch key";
        }

        public Hotkey Value { set { Text = value.ToString(); } }

        protected override bool ProcessCmdKey(ref Message msg, Keys data)
        {
            Keys key = data & Keys.KeyCode;
            if (Hotkey.IsModifier(key)) return true;
            // Tab and Escape still work as usual.
            if ((data & Keys.Modifiers) == 0 && (key == Keys.Tab || key == Keys.Escape)) return base.ProcessCmdKey(ref msg, data);
            uint mods = 0;
            if ((data & Keys.Control) != 0) mods |= Hotkey.ModCtrl;
            if ((data & Keys.Alt) != 0) mods |= Hotkey.ModAlt;
            if ((data & Keys.Shift) != 0) mods |= Hotkey.ModShift;
            if (Picked != null) Picked(new Hotkey(mods, key));
            return true;
        }
    }
}
