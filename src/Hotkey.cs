using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace HeadphoneToggle
{
    public struct Hotkey : IEquatable<Hotkey>
    {
        public const uint ModAlt = 1, ModCtrl = 2, ModShift = 4, ModWin = 8, ModNoRepeat = 0x4000;

        public readonly uint Mods;
        public readonly Keys Key;

        public Hotkey(uint mods, Keys key) { Mods = mods; Key = key & Keys.KeyCode; }

        public static readonly Hotkey Default = new Hotkey(0, Keys.F8);

        // Used while another program holds the chosen key.
        public Hotkey Backup { get { return new Hotkey(Mods | ModCtrl | ModAlt, Key); } }

        // A bare key is taken away from every other program, so keys needed for typing are refused.
        public bool IsSafe
        {
            get
            {
                if (Key == Keys.None || IsModifier(Key)) return false;
                if ((Mods & (ModAlt | ModCtrl | ModWin)) != 0) return true;
                if (Key >= Keys.F1 && Key <= Keys.F24) return true;
                if (Key >= Keys.BrowserBack && Key <= Keys.LaunchApplication2) return true;
                return Key == Keys.Pause || Key == Keys.Scroll || Key == Keys.Insert || Key == Keys.Apps;
            }
        }

        public static bool IsModifier(Keys k)
        {
            k &= Keys.KeyCode;
            return k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin
                || k == Keys.LControlKey || k == Keys.RControlKey || k == Keys.LShiftKey || k == Keys.RShiftKey
                || k == Keys.LMenu || k == Keys.RMenu;
        }

        public override string ToString()
        {
            List<string> p = new List<string>();
            if ((Mods & ModCtrl) != 0) p.Add("Ctrl");
            if ((Mods & ModAlt) != 0) p.Add("Alt");
            if ((Mods & ModShift) != 0) p.Add("Shift");
            if ((Mods & ModWin) != 0) p.Add("Win");
            p.Add(NameOf(Key));
            return string.Join("+", p.ToArray());
        }

        static string NameOf(Keys k)
        {
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            return k.ToString();
        }

        public static bool TryParse(string text, out Hotkey result)
        {
            result = Default;
            if (string.IsNullOrEmpty(text)) return false;
            uint mods = 0;
            Keys key = Keys.None;
            foreach (string raw in text.Split('+'))
            {
                string part = raw.Trim();
                switch (part.ToLowerInvariant())
                {
                    case "ctrl": mods |= ModCtrl; continue;
                    case "alt": mods |= ModAlt; continue;
                    case "shift": mods |= ModShift; continue;
                    case "win": mods |= ModWin; continue;
                }
                if (key != Keys.None) return false;
                if (part.Length == 1 && char.IsDigit(part[0])) key = Keys.D0 + (part[0] - '0');
                else if (!Enum.TryParse(part, true, out key) || !Enum.IsDefined(typeof(Keys), key)) return false;
            }
            Hotkey h = new Hotkey(mods, key);
            if (!h.IsSafe) return false;
            result = h;
            return true;
        }

        public bool Equals(Hotkey other) { return Mods == other.Mods && Key == other.Key; }
        public override bool Equals(object obj) { return obj is Hotkey && Equals((Hotkey)obj); }
        public override int GetHashCode() { return ((int)Mods << 16) ^ (int)Key; }
    }
}
