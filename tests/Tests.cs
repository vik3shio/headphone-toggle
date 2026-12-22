using System;
using System.Collections.Generic;
using System.Windows.Forms;
using HeadphoneToggle;

// Checks the decisions without needing any sound hardware.
static class Tests
{
    static int failed, passed;

    static void Equal(object expected, object actual, string what)
    {
        if (object.Equals(expected, actual)) { passed++; return; }
        failed++;
        Console.WriteLine("FAIL  " + what + ": expected " + expected + ", got " + actual);
    }

    static OutputDevice Dev(string name, string bus, FormFactor form, bool active)
    {
        int open = name.IndexOf('(');
        string adapter = open < 0 ? name : name.Substring(open + 1, name.LastIndexOf(')') - open - 1);
        return new OutputDevice { Id = "{" + name + "}", Name = name, Adapter = adapter, Bus = bus, Form = form, Active = active };
    }

    static readonly OutputDevice
        Speakers = Dev("Speakers (Realtek(R) Audio)", "HDAUDIO", FormFactor.Speakers, true),
        Aux = Dev("Headphones (Realtek(R) Audio)", "HDAUDIO", FormFactor.Headphones, true),
        Dongle = Dev("Speakers (Logitech PRO X Wireless Gaming Headset)", "USB", FormFactor.Speakers, true),
        Screen = Dev("DELL S2721DGF (NVIDIA High Definition Audio)", "HDAUDIO", FormFactor.DigitalDisplay, true);

    static OutputDevice Off(OutputDevice d)
    {
        return new OutputDevice { Id = d.Id, Name = d.Name, Adapter = d.Adapter, Bus = d.Bus, Form = d.Form, Active = false };
    }

    static string Next(Config cfg, OutputDevice current, params OutputDevice[] devices)
    {
        cfg.Remember(current);
        Decision d = Decider.Decide(devices, current.Id, cfg);
        return d.Target == null ? d.Problem : d.Target.Name;
    }

    static int Main()
    {
        // What each kind of device is taken for
        Equal(Role.Speakers, Classifier.Guess(Speakers), "Realtek speakers");
        Equal(Role.Headphones, Classifier.Guess(Aux), "Realtek headphone jack");
        Equal(Role.Headphones, Classifier.Guess(Dongle), "USB headset that Windows calls Speakers");
        Equal(Role.Headphones, Classifier.Guess(Dev("Speakers (HyperX Cloud Flight Wireless)", "USB", FormFactor.Speakers, true)), "HyperX dongle that Windows calls Speakers");
        Equal(Role.Ignore, Classifier.Guess(Screen), "monitor over HDMI");
        Equal(Role.Headphones, Classifier.Guess(Dev("Realtek HD Audio 2nd output (Realtek(R) Audio)", "HDAUDIO", FormFactor.Speakers, true)), "front panel jack");
        Equal(Role.Speakers, Classifier.Guess(Dev("Speakers (Realtek USB Audio)", "USB", FormFactor.Speakers, true)), "Realtek chip wired over USB");
        Equal(Role.Headphones, Classifier.Guess(Dev("Headphones (Realtek USB Audio)", "USB", FormFactor.Headphones, true)), "its headphone jack");
        Equal(Role.Ignore, Classifier.Guess(Dev("Realtek Digital Output (Realtek(R) Audio)", "HDAUDIO", FormFactor.Spdif, true)), "optical output");
        Equal(Role.Headphones, Classifier.Guess(Dev("Headphones (WH-1000XM5)", "BTHENUM", FormFactor.Headphones, true)), "Bluetooth headphones");
        Equal(Role.Ignore, Classifier.Guess(Dev("Headset (WH-1000XM5 Hands-Free AG Audio)", "BTHHFENUM", FormFactor.Headset, true)), "Bluetooth call channel");
        Equal(Role.Ignore, Classifier.Guess(Dev("Speakers (Steam Streaming Speakers)", "ROOT", FormFactor.Speakers, true)), "virtual device");
        Equal(Role.Speakers, Classifier.Guess(Dev("Speakers (USB Speaker Bar)", "USB", FormFactor.Speakers, true)), "USB speakers");
        Equal(Role.Ignore, Classifier.Guess(Dev("Speakers (USB-C Dock Audio)", "USB", FormFactor.Speakers, true)), "USB dock");

        // Back and forth
        Config c = new Config();
        Equal(Aux.Name, Next(c, Speakers, Speakers, Aux, Screen), "speakers to aux");
        Equal(Speakers.Name, Next(c, Aux, Speakers, Aux, Screen), "aux to speakers");
        c = new Config();
        Equal(Dongle.Name, Next(c, Speakers, Screen, Speakers, Dongle), "speakers to USB headset");
        Equal(Speakers.Name, Next(c, Dongle, Screen, Speakers, Dongle), "USB headset to speakers");
        Equal(Aux.Name, Next(new Config(), Screen, Screen, Speakers, Aux), "monitor to headphones");
        Equal(Speakers.Name, Next(new Config(), Screen, Screen, Speakers), "monitor to speakers without headphones");

        // Both headphones connected: aux first, then whichever was used last
        Equal(Aux.Name, Next(new Config(), Speakers, Dongle, Speakers, Aux), "jack before an idle dongle");
        c = new Config();
        Next(c, Dongle, Dongle, Speakers, Aux);
        Equal(Dongle.Name, Next(c, Speakers, Dongle, Speakers, Aux), "returns to the headphones used last");
        Equal(Aux.Name, Next(c, Speakers, Off(Dongle), Speakers, Aux), "falls back when those are gone");

        // Nothing to switch to
        Equal("No headphones connected", Next(new Config(), Speakers, Speakers, Off(Aux), Screen), "no headphones");
        Equal("Speakers are switched off", Next(new Config(), Aux, Off(Speakers), Aux), "driver disables the speakers");
        Equal("No speakers found", Next(new Config(), Dongle, Dongle, Screen), "no speakers at all");
        Equal("No headphones connected", Decider.Decide(new OutputDevice[0], "", new Config()).Problem, "no devices");

        // The user's own choices win, also after the dongle moves to another USB port
        c = new Config();
        c.SetRole(Screen, Role.Speakers);
        c.SetRole(Speakers, Role.Ignore);
        Equal(Screen.Name, Next(c, Dongle, Screen, Speakers, Dongle), "chosen speakers");
        Config copy = new Config();
        copy.Parse(c.Serialize().Split('\n'));
        Equal(c.Serialize(), copy.Serialize(), "settings survive saving and loading");
        copy.SetRole(Dongle, Role.Ignore);
        OutputDevice moved = Dev("Speakers (2- Logitech PRO X Wireless Gaming Headset)", "USB", FormFactor.Speakers, true);
        Equal(Role.Ignore, copy.RoleOf(moved), "same device on another port");
        copy.Parse(new[] { "junk", "=x", "hotkey=Q", "device=Headphones", "device=7|a|b", "device=Bogus|a|b" });
        Equal(Hotkey.Default, copy.Key, "bad lines are ignored");

        // Keys
        foreach (string s in new[] { "F7", "Pause", "Ctrl+Alt+F7", "Ctrl+Shift+H", "Win+F9", "Alt+1", "F13" })
        {
            Hotkey h;
            Equal(true, Hotkey.TryParse(s, out h), "reads " + s);
            Equal(s, h.ToString(), "writes " + s);
        }
        foreach (string s in new[] { "", "A", "Space", "Shift+A", "Ctrl", "Ctrl+A+B", "nonsense", "D5", "Return" })
        {
            Hotkey h;
            Equal(false, Hotkey.TryParse(s, out h), "refuses '" + s + "'");
        }

        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
