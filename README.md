# HeadphoneToggle

One key switches Windows 11 sound between your headphones and your speakers. It works with aux, USB, wireless dongle and Bluetooth headphones.

Press **F8** (**Fn+F8** on some laptops). A small message shows where your sound is now going:

- on speakers: switches to the headphones that are connected
- on headphones: switches back to the Realtek speakers

## Install

1. Open [Releases](../../releases/latest) and download `HeadphoneToggle.exe`.
2. Double-click it. If Windows says it protected your PC, click **More info**, then **Run anyway**. That message appears because the program is not signed with a paid certificate.

It installs for your user only, starts with Windows and sits in the tray. Do the same on every PC you want it on.

To build it yourself instead, clone this repository and run `build.cmd install`. It uses the compiler that comes with Windows.

## Change the key or the devices

Open **HeadphoneToggle** from the Start menu.

- **Switch key:** click the box and press the key you want. If another program already uses it, Ctrl+Alt plus that key works until it is free.
- **Your sound outputs:** each output is labelled Headphones, Speakers or Not used. The labels are guesses, so fix any that are wrong.

You can also left-click the tray icon to switch, or right-click it to pick an output.

To use a mouse button, a Stream Deck or a laptop's special key, have it run:

```
%LOCALAPPDATA%\Programs\HeadphoneToggle\HeadphoneToggle.exe --toggle
```

## If aux headphones do not switch

Windows can only switch between outputs it lists separately. Some Realtek drivers treat the aux jack and the speakers as one output, or turn the speakers off while something is plugged in.

- **Desktop PC:** open Realtek Audio Console > Device advanced settings, and choose to play two different audio streams from the front and rear outputs. The front jack then becomes its own output.
- **Laptop:** many laptop drivers do not have that setting, and HeadphoneToggle then says "Speakers are switched off". A small USB to 3.5 mm adapter gives the headphones their own output.

USB, dongle and Bluetooth headphones are always separate, so they are not affected.

## If one app does not switch

Some apps have their own output setting. In Discord, Zoom and similar, set the output to **Default**. In Windows, check Settings > System > Sound > Volume mixer.

## Uninstall

Settings > Apps > Installed apps > HeadphoneToggle > Uninstall.

## How it is tested

Every change is built and tested on a Windows machine at GitHub with two virtual sound outputs. The test installs the program, presses the real key and checks where Windows plays sound. See `tests/`.
