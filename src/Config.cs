using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace HeadphoneToggle
{
    public sealed class Config
    {
        public Hotkey Key = Hotkey.Default;
        public string LastHeadphones = "";
        public string LastSpeakers = "";

        sealed class Choice { public Role Role; public string Id; public string Name; }
        readonly List<Choice> choices = new List<Choice>();

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "HeadphoneToggle", "settings.ini");
            }
        }

        // What the user chose for this device, or the best guess.
        public Role RoleOf(OutputDevice d)
        {
            foreach (Choice c in choices) if (c.Id == d.Id) return c.Role;
            string plain = Classifier.PlainName(d.Name);
            foreach (Choice c in choices) if (Classifier.PlainName(c.Name) == plain) return c.Role;
            return Classifier.Guess(d);
        }

        public void SetRole(OutputDevice d, Role role)
        {
            choices.RemoveAll(delegate(Choice c) { return c.Id == d.Id; });
            choices.Add(new Choice { Role = role, Id = d.Id, Name = d.Name });
        }

        // Remembers a device that is in use, so the next switch comes back to it.
        public bool Remember(OutputDevice d)
        {
            Role role = RoleOf(d);
            if (role == Role.Headphones && LastHeadphones != d.Id) { LastHeadphones = d.Id; return true; }
            if (role == Role.Speakers && LastSpeakers != d.Id) { LastSpeakers = d.Id; return true; }
            return false;
        }

        public static Config Load(string path)
        {
            Config cfg = new Config();
            try { if (File.Exists(path)) cfg.Parse(File.ReadAllLines(path, Encoding.UTF8)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return cfg;
        }

        public void Parse(IEnumerable<string> lines)
        {
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                if (key == "hotkey") { Hotkey h; if (Hotkey.TryParse(value, out h)) Key = h; }
                else if (key == "last-headphones") LastHeadphones = value;
                else if (key == "last-speakers") LastSpeakers = value;
                else if (key == "device")
                {
                    string[] p = value.Split(new[] { '|' }, 3);
                    Role role;
                    if (p.Length == 3 && Enum.TryParse(p[0], true, out role) && Enum.IsDefined(typeof(Role), role))
                        choices.Add(new Choice { Role = role, Id = p[1], Name = p[2] });
                }
            }
        }

        public string Serialize()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("hotkey=" + Key);
            sb.AppendLine("last-headphones=" + LastHeadphones);
            sb.AppendLine("last-speakers=" + LastSpeakers);
            foreach (Choice c in choices) sb.AppendLine("device=" + c.Role + "|" + c.Id + "|" + c.Name);
            return sb.ToString();
        }

        public void Save(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, Serialize(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
