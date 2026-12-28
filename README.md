# ZoneOut

Control **Sony INZONE™** headsets from macOS, Windows and Linux, without INZONE Hub.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/mac-dark.png">
    <img src="docs/mac-light.png" width="300" alt="ZoneOut on macOS: battery levels, noise control, volume, game/chat balance and sidetone in a menu bar panel">
  </picture>
  &nbsp;&nbsp;
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/windows-dark.png">
    <img src="docs/windows-light.png" width="300" alt="ZoneOut on Windows: the same controls in a flyout above the taskbar">
  </picture>
</p>

* **Noise control:** noise cancelling, ambient sound with adjustable level and voice focus, or off
* **Sound:** volume, hardware game/chat balance, and sidetone (hearing your own voice)
* **Battery:** left bud, right bud and case, or the headset
* **Headset settings:** auto power off, voice guidance and its language, noise control at power-on

There are four ways to use it:

| | Platform | Written in |
| :--- | :--- | :--- |
| [**Mac app**](#mac-app) | macOS 14 or later | Swift, no dependencies |
| [**Windows app**](#windows-app) | Windows 10 and 11, 64-bit | C#, no dependencies |
| [**Command line**](#command-line) | macOS, Linux | Python |
| [**Qt app**](#qt-app) | Linux (also runs on macOS) | Python, PyQt6 |

## Supported headsets

| Headset | USB ID | Status |
| :--- | :--- | :--- |
| INZONE Buds | `054c:0ec2` | Tested on macOS with the Mac app and the command line; not yet tested with the Windows app |
| INZONE H9 II | `054c:0fa8` | Supported by the original Linux project; not yet tested with the Mac or Windows app |

**INZONE Buds:** set the slide switch on the USB transceiver to **PC**. In the PS5/MOBILE position it plays sound but can't be controlled.

## Mac app

A native menu bar app that can open at login and notify you about low battery, microphone mute and noise control changes.

There is no download yet, so build it yourself. You need Xcode.

```bash
git clone https://github.com/v1sionaire/zoneout.git
cd zoneout
macos/build-app.sh
```

Then move `macos/build/ZoneOut.app` to your Applications folder and open it. Look for the earbuds or headphones icon in the menu bar.

* **To start it automatically,** turn on **Settings › General › Open at login**. Move the app to Applications first, because macOS remembers where it was.
* **If you can't see the icon,** open the app again to show its settings window. Other menu bar icons or the notch may be hiding it.
* The app controls one headset at a time.

## Windows app

A native tray app that can start when you sign in and show the same notifications as the Mac app.

> **Not yet tested with a real headset.** The app itself is tested on Windows, and it uses the same commands as the Mac app, but nobody has connected a headset to it yet. Please [report](https://github.com/v1sionaire/zoneout/issues) how it goes.

There is no download page yet. If you are signed in to GitHub, open the latest successful [Windows app run](https://github.com/v1sionaire/zoneout/actions/workflows/windows.yml) and download **ZoneOut-windows-x64**. To build it yourself, install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and run:

```powershell
dotnet publish windows/ZoneOut -c Release -r win-x64 -o windows/publish
```

Put `ZoneOut.exe` in a folder where it can stay, then open it. Look for its icon next to the clock, or under the **^** arrow.

* **Windows may warn you** that the app is from an unknown publisher, because it isn't signed.
* **To start it automatically,** open its settings and turn on **Start when you sign in**. If you move `ZoneOut.exe` later, turn it on again.
* The app controls one headset at a time.

## Command line

### Install

You need Python 3.8 or later. From the cloned repository, with [uv](https://docs.astral.sh/uv/):

```bash
uv tool install .
```

`pip install .` in a virtual environment works too. macOS needs no drivers or `sudo`. On Linux, do the [Linux setup](#linux-setup) first.

### Use

```bash
zoneout --get-all                          # show every setting
zoneout --get battery                      # print one value, for scripts and status bars
zoneout --set volume 20                    # change a setting
zoneout --set nc_mode 2 --set sidetone 10  # change several
zoneout --monitor                          # print changes as they happen
zoneout --list-devices                     # show connected headsets
```

| Setting | Values | Meaning |
| :--- | :--- | :--- |
| `volume` | 0–30 | Volume |
| `balance` | 0–100 | 0 = all game, 50 = even, 100 = all chat |
| `sidetone` | 0–10 | How loudly you hear your own voice |
| `nc_mode` | 0, 1, 2 | Off, noise cancelling, ambient sound |
| `ambient_level` | 1–20 | Ambient sound level; also switches to ambient sound and turns voice focus off |
| `focus_voice` | 0, 1 | Focus on voices; also switches to ambient sound at level 20 |
| `auto_off` | 0, 5, 10, 15, 30, 60, 180 | Minutes until power off; 0 = never. The Buds use 0 or 15 |
| `notif` | 0, 1 | Voice guidance and beeps |
| `language` | 0, 1, 2 | Voice guidance in English, Japanese, Chinese |
| `boot_nc` | 0–3 | Noise control at power-on: off, noise cancelling, ambient, same as last time |
| `boot_bt` | 0–2 | Bluetooth at power-on: off, on, same as last time (not on the Buds) |
| `battery` | 0–100 | Read-only. For the Buds, the bud with less charge |
| `mic_muted`, `mic_connected` | 0, 1 | Read-only |

### More than one headset

`--get`, `--get-all` and `--monitor` cover every connected headset. `--set` needs to know which one:

```bash
zoneout --device h9 --set volume 20
```

## Qt app

The original desktop app, with one pane per connected headset and a tray icon.

```bash
uv tool install '.[gui]'
zoneout-gui          # open the window
zoneout-gui --tray   # start in the tray
```

To add it to your Linux app menu and start it at login:

```bash
mkdir -p ~/.local/share/applications ~/.local/share/icons/hicolor/512x512/apps ~/.config/autostart
cp desktop/zoneout.desktop ~/.local/share/applications/
cp src/zoneout/gui/resources/zoneout.png ~/.local/share/icons/hicolor/512x512/apps/
cp desktop/zoneout-tray.desktop ~/.config/autostart/
```

If `~/.local/bin` is not on your session's `PATH`, change `Exec=` in both files to the full path of `zoneout-gui`.

## Linux setup

Install `hidapi`. On Arch Linux:

```bash
sudo pacman -S hidapi python-setuptools
```

Linux allows only root to control USB HID devices by default. To allow your user, create `/etc/udev/rules.d/99-zoneout.rules`:

```
SUBSYSTEM=="usb", ATTRS{idVendor}=="054c", ATTRS{idProduct}=="0fa8", MODE="0666"
KERNEL=="hidraw*", ATTRS{idVendor}=="054c", ATTRS{idProduct}=="0fa8", MODE="0666"
SUBSYSTEM=="usb", ATTRS{idVendor}=="054c", ATTRS{idProduct}=="0ec2", MODE="0666"
KERNEL=="hidraw*", ATTRS{idVendor}=="054c", ATTRS{idProduct}=="0ec2", MODE="0666"
```

Reload the rules, then unplug the transceiver and plug it back in:

```bash
sudo udevadm control --reload-rules && sudo udevadm trigger
```

## Troubleshooting

* **"The headset is not answering" or "Headset not connected":** take the buds out of the case, or turn the headset on. The transceiver stays silent when no headset is connected to it.
* **"Set to PS5/MOBILE":** move the slide switch on the transceiver to PC.
* **Two outputs:** in PC mode the Buds appear as **INZONE Buds - Game** and **INZONE Buds - Chat**. The balance setting mixes between them.

## Development

```
macos/      Mac app (Swift package, tests and build script)
windows/    Windows app (C# and WPF, tests and an app check)
src/        Python library, command line and Qt app
desktop/    Linux launchers
SPECS.md    The USB protocol, worked out by reverse engineering
```

Run the Mac app's tests:

```bash
swift test --package-path macos
```

With a headset connected, this also changes each setting on it for a few seconds and restores it:

```bash
ZONEOUT_LIVE=1 swift test --package-path macos
```

Run the Windows app's tests, on any system with the .NET 10 SDK:

```bash
dotnet test windows/ZoneOut.Tests
```

GitHub Actions also builds the Windows app, clicks through it on Windows and saves screenshots.

## Credits

ZoneOut was created by Marcin Jakubowski as a Linux controller and Python library. This repository builds on it with macOS support and native Mac and Windows apps. The Buds' status layout was cross-checked against the protocol notes of [OpenInzone](https://github.com/penguinwokrs/openinzone).

Released under the [MIT License](LICENSE).

This project is not affiliated with, endorsed by, or connected to Sony Group Corporation. "Sony" and "INZONE" are registered trademarks of Sony Group Corporation.
