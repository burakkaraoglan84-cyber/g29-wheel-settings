# G29 Wheel Settings

[Türkçe](README.tr.md)

A small app for adjusting the Logitech G29 racing wheel on Windows and Linux, in English and Turkish.

![G29 Wheel Settings](docs/screenshot-en.png)

## Features

- **Centering stiffness, damping, friction and rotation range** (40° to 900°), applied as you move the sliders
- **Profiles** you can edit, add and delete; the last one you used is applied when the app opens
- **Center gap**, which leaves the wheel loose around the center *(Windows)*
- **Game feel** for Forza Horizon 6: dirt, bumps, rumble strips, crashes, road vibration and cornering weight, without G HUB *(Windows)*
- **Game driver** (experimental), which lets games send their own forces to the wheel without G HUB, with a force limit for crashes *(Windows)*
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

## Feeling the game (Windows)

Choose one of the two modes at the top of the app. Keep the app open while you play.

### My settings

Your own stiffness, damping, friction and rotation apply. In Forza Horizon 6, the app also creates road forces from the data the game sends out:

1. In the game, open **Settings › HUD and Gameplay**.
2. Set **Data Out** to On, **Data Out IP Address** to `127.0.0.1` and **Data Out IP Port** to `5607`.
3. Start driving. The app shows **Receiving game data**.

### Game settings (experimental)

The game controls the forces, and you adjust them in the game's own force feedback settings.

1. Close the game, choose **Game settings** and press **Install game driver**. It installs for your user only and does not need administrator rights.
2. Start the game. If the wheel gets too hard in a crash, lower **Force limit**.

To undo this, close the game and press **Remove game driver**. After you update the app, open it once and then restart the game, because games load the driver only when they start.

> The game driver is unsigned and is loaded into the game. How anti-cheat systems react to it is unknown, so try it offline first. It has been used with Forza Horizon 6. Euro Truck Simulator 2 uses the same interface but has not been tried yet. If Logitech's own driver is installed, the app leaves the forces to it.

## Good to know

- On Linux, the kernel driver provides the games' forces, and this app does not change them. Center gap, game feel and the game driver are not in the Linux version.
- Only the G29 is supported. The G920 and G923 use different commands.
- Profiles are stored in `%APPDATA%\G29 Wheel Settings\profiles.json` on Windows and `~/.config/g29-wheel-settings/profiles.json` on Linux. The format is the same.
- The app does not connect to the internet. Game data is only received from your own computer.

## Build

**Windows:** no SDK is needed. The script uses the C# compiler that ships with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

The app is written to `build\`. Leave out `-Test` to skip the tests. The tests never write to a connected wheel.

The game driver is included prebuilt in `driver/`. To build it yourself, run `sh driver/build.sh path/to/zig` with [Zig](https://ziglang.org) 0.17.1.

**Linux:** `sh linux/build.sh` creates the `.deb` and `.tar.gz` files in `build/`. Run the tests with `cd linux && python3 test.py`.

## Credits and license

The wheel commands are based on the Linux [hid-lg4ff](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-lg4ff.c) driver and [new-lg4ff](https://github.com/berarma/new-lg4ff). Licensed under [GPL-2.0-or-later](LICENSE).

This is an unofficial project, not affiliated with or endorsed by Logitech. Logitech and G29 are trademarks of their owner. Use at your own risk.
