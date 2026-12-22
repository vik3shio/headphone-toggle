using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace HeadphoneToggle
{
    public enum Role { Ignore, Headphones, Speakers }

    // Values from the Windows EndpointFormFactor enumeration.
    public enum FormFactor
    {
        RemoteNetwork = 0, Speakers = 1, LineLevel = 2, Headphones = 3, Microphone = 4, Headset = 5,
        Handset = 6, DigitalPassthrough = 7, Spdif = 8, DigitalDisplay = 9, Unknown = 10
    }

    public sealed class OutputDevice
    {
        public string Id = "";
        public string Name = "";       // "Headphones (Realtek(R) Audio)"
        public string Adapter = "";    // "Realtek(R) Audio"
        public string Bus = "";        // "HDAUDIO", "USB", "BTHENUM", ...
        public FormFactor Form = FormFactor.Unknown;
        public bool Active = true;     // false: known to Windows, but nothing is plugged in
    }

    public interface IAudio
    {
        List<OutputDevice> GetOutputs();
        string GetDefaultId();
        void SetDefault(string id);
        // Returns false when the volume cannot be read.
        bool TryGetVolume(string id, out int percent, out bool muted);
    }

    // Guesses what a device is from what Windows reports about it.
    public static class Classifier
    {
        static readonly string[] HeadphoneWords =
            { "headphone", "headset", "earphone", "earbud", "airpods", "buds", "head phone" };
        static readonly string[] ScreenWords =
            { "hdmi", "displayport", "display audio", "spdif", "s/pdif", "digital output", "optical" };
        static readonly string[] NotHeadphoneWords =
            { "monitor", "dock", "display", "capture", "webcam", "mixer" };

        public static Role Guess(OutputDevice d)
        {
            string name = Lower(d.Name), adapter = Lower(d.Adapter);
            string text = name + " " + adapter;

            // The low-quality call channel of a Bluetooth headset. The stereo one is what people want.
            if (text.Contains("hands-free") || text.Contains("handsfree")) return Role.Ignore;
            if (d.Form == FormFactor.Spdif || d.Form == FormFactor.DigitalDisplay || HasAny(text, ScreenWords))
                return Role.Ignore;
            if (IsVirtual(d)) return Role.Ignore;
            if (d.Form == FormFactor.Headphones || d.Form == FormFactor.Headset || d.Form == FormFactor.Handset)
                return Role.Headphones;
            if (HasAny(text, HeadphoneWords)) return Role.Headphones;

            if (IsOnboard(d))
            {
                // Realtek's name for the front-panel jack when it runs as its own device.
                if (text.Contains("2nd output") || text.Contains("front")) return Role.Headphones;
                return Role.Speakers;
            }
            if (IsUsb(d) || IsBluetooth(d))
            {
                // Windows calls most USB headsets "Speakers (...)", so only the product name counts here.
                if (adapter.Contains("speaker") || adapter.Contains("soundbar")) return Role.Speakers;
                if (HasAny(adapter, NotHeadphoneWords)) return Role.Ignore;
                return Role.Headphones;
            }
            return Role.Ignore;
        }

        // Lower comes first when nothing was used recently.
        public static int Rank(OutputDevice d, Role role)
        {
            if (role == Role.Speakers) return Lower(d.Adapter).Contains("realtek") ? 0 : IsOnboard(d) ? 1 : 2;
            // A jack or a Bluetooth headset is listed only while it is connected. A wireless dongle is
            // listed even when the headset is switched off, so it goes last.
            if (IsOnboard(d)) return 0;
            if (IsBluetooth(d)) return 1;
            if (IsUsb(d)) return 2;
            return 3;
        }

        public static bool IsOnboard(OutputDevice d)
        {
            // Some desktop boards wire their Realtek chip over USB, so the name is checked first.
            if (Lower(d.Adapter).Contains("realtek")) return true;
            string b = Lower(d.Bus);
            return b == "hdaudio" || b == "intelaudio" || b == "soundwire" || b == "acpi";
        }

        public static bool IsUsb(OutputDevice d) { return Lower(d.Bus).StartsWith("usb"); }
        public static bool IsBluetooth(OutputDevice d) { return Lower(d.Bus).StartsWith("bth"); }
        static bool IsVirtual(OutputDevice d)
        {
            string b = Lower(d.Bus);
            return b == "root" || (b == "swd" && !Lower(d.Adapter).Contains("realtek"));
        }

        // Windows adds "2- " when a USB device moves to another port.
        public static string PlainName(string name)
        {
            return Regex.Replace(name ?? "", @"(^|\()\d+- ", "$1").Trim();
        }

        static string Lower(string s) { return (s ?? "").ToLowerInvariant(); }
        static bool HasAny(string text, string[] words)
        {
            foreach (string w in words) if (text.Contains(w)) return true;
            return false;
        }
    }

    public sealed class Decision
    {
        public OutputDevice Target;   // null: nothing to switch to
        public Role Role;
        public string Problem = "";
        public string Hint = "";
    }

    public static class Decider
    {
        public static Decision Decide(IList<OutputDevice> devices, string currentId, Config cfg)
        {
            OutputDevice current = null;
            foreach (OutputDevice d in devices) if (d.Id == currentId) current = d;
            Role currentRole = current == null ? Role.Ignore : cfg.RoleOf(current);

            OutputDevice phones = Pick(devices, Role.Headphones, cfg.LastHeadphones, cfg);
            OutputDevice speakers = Pick(devices, Role.Speakers, cfg.LastSpeakers, cfg);

            if (currentRole == Role.Headphones)
            {
                if (speakers != null) return Go(speakers, Role.Speakers);
                if (HasInactive(devices, Role.Speakers, cfg))
                    return Fail("Speakers are switched off", "The sound driver turns them off while the headphone jack is in use.");
                return Fail("No speakers found", "Open the settings to choose which device is your speakers.");
            }
            if (phones != null) return Go(phones, Role.Headphones);
            if (currentRole != Role.Speakers && speakers != null) return Go(speakers, Role.Speakers);
            return Fail("No headphones connected", "Plug them in, or choose them in the settings.");
        }

        static OutputDevice Pick(IList<OutputDevice> devices, Role role, string lastId, Config cfg)
        {
            OutputDevice best = null;
            foreach (OutputDevice d in devices)
            {
                if (!d.Active || cfg.RoleOf(d) != role) continue;
                if (d.Id == lastId) return d;
                if (best == null || Classifier.Rank(d, role) < Classifier.Rank(best, role)) best = d;
            }
            return best;
        }

        static bool HasInactive(IList<OutputDevice> devices, Role role, Config cfg)
        {
            foreach (OutputDevice d in devices) if (!d.Active && cfg.RoleOf(d) == role) return true;
            return false;
        }

        static Decision Go(OutputDevice d, Role role) { return new Decision { Target = d, Role = role }; }
        static Decision Fail(string problem, string hint) { return new Decision { Problem = problem, Hint = hint }; }
    }
}
