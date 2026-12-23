# G29 Wheel Settings

[Türkçe](README.tr.md)

A small Windows app for adjusting the Logitech G29 racing wheel. One `.exe`, no installation, in English and Turkish.

![G29 Wheel Settings](docs/screenshot-en.png)

## Features

- **Centering stiffness, damping, friction and rotation range** (40° to 900°), applied as you move the sliders
- **Profiles** you can edit, add and delete; the last one you used is applied when the app opens
- **Keep settings while gaming**, which restores your settings every 3 seconds if a game changes them
- **Live view** of the steering angle and pedals

## Install

1. Download `G29.Wheel.Settings.exe` from [Releases](../../releases/latest).
2. Set the switch on the wheel to **PS3**, then plug in the USB cable and the power adapter.
3. Let the wheel finish its self-calibration, then open the app.

Requires Windows 10 or 11. The app is not code-signed, so Windows may show a warning the first time you open it.

## Good to know

- Games need the Logitech driver, installed with G HUB, for road and collision forces. This app does not replace it and does not change how strong those forces are. Use the game's own force feedback setting for that.
- Only the G29 is supported. The G920 and G923 use different commands.
- Profiles are stored in `%APPDATA%\G29 Wheel Settings\profiles.json`.
- The app does not connect to the internet.

## Build

No SDK is needed. The script uses the C# compiler that ships with Windows:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

The app is written to `build\`. Leave out `-Test` to skip the tests. The tests never write to a connected wheel.

## Credits and license

The wheel commands are based on the Linux [hid-lg4ff](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-lg4ff.c) driver and [new-lg4ff](https://github.com/berarma/new-lg4ff). Licensed under [GPL-2.0-or-later](LICENSE).

This is an unofficial project, not affiliated with or endorsed by Logitech. Logitech and G29 are trademarks of their owner. Use at your own risk.
