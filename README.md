# G29 Wheel Settings

[Türkçe](README.tr.md)

A small app for adjusting the Logitech G29 racing wheel on Windows and Linux, in English and Turkish.

![G29 Wheel Settings](docs/screenshot-en.png)

## Features

- **Centering stiffness, damping, friction and rotation range** (40° to 900°), applied as you move the sliders
- **Profiles** you can edit, add and delete; the last one you used is applied when the app opens
- **Keep settings while gaming**, which restores your settings every 3 seconds if a game changes them
- **Live view** of the steering angle and pedals

## Install

Set the switch on the wheel to **PS3**, then plug in the USB cable and the power adapter. Let the wheel finish its self-calibration before you open the app.

### Windows 10 and 11

Download `G29.Wheel.Settings.exe` from [Releases](../../releases/latest) and open it. There is nothing to install. The app is not code-signed, so Windows may show a warning the first time.

### Ubuntu, Linux Mint, Debian

Download the `.deb` file from [Releases](../../releases/latest) and open it with your software installer, or run this in the download folder:

```sh
sudo apt install ./g29-wheel-settings_*_all.deb
```

### Fedora, Arch and others

Download the `linux.tar.gz` file from [Releases](../../releases/latest), then run:

```sh
tar xf g29-wheel-settings-*-linux.tar.gz
./g29-wheel-settings-*/install.sh
```

It installs for your user only and tells you if GTK 3 for Python is missing. The first time you connect the wheel, press **Allow access** in the app. To uninstall, run `install.sh --uninstall`.

> The Linux version is tested on Ubuntu, Fedora and Arch with a simulated wheel, but not yet with a real G29. If you try it, please [report how it went](../../issues).

![Linux version](docs/screenshot-linux-en.png)

## Good to know

- On Windows, games need the Logitech driver, installed with G HUB, for road and collision forces. On Linux, the kernel driver provides them. This app does not replace either one and does not change how strong those forces are. Use the game's own force feedback setting for that.
- Only the G29 is supported. The G920 and G923 use different commands.
- Profiles are stored in `%APPDATA%\G29 Wheel Settings\profiles.json` on Windows and `~/.config/g29-wheel-settings/profiles.json` on Linux. The format is the same.
- The app does not connect to the internet.

## Build

**Windows:** no SDK is needed. The script uses the C# compiler that ships with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

The app is written to `build\`. Leave out `-Test` to skip the tests. The tests never write to a connected wheel.

**Linux:** `sh linux/build.sh` creates the `.deb` and `.tar.gz` files in `build/`. Run the tests with `cd linux && python3 test.py`.

## Credits and license

The wheel commands are based on the Linux [hid-lg4ff](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-lg4ff.c) driver and [new-lg4ff](https://github.com/berarma/new-lg4ff). Licensed under [GPL-2.0-or-later](LICENSE).

This is an unofficial project, not affiliated with or endorsed by Logitech. Logitech and G29 are trademarks of their owner. Use at your own risk.
