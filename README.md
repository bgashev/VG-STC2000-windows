# VG-STC2000 on Windows

[Русский](README.ru.md)

Unofficial driver that turns the Samsung VG-STC2000 TV camera into a regular Windows webcam. Not affiliated with Samsung.

## Install

1. Download `VG-STC2000-Cam-Driver.exe` from [Releases](../../releases/latest), run it and press **Install**. Internet is required: the installer downloads the camera firmware (0.7 MB).
2. Plug the camera in. If it is already in USB, unplug it and plug it in again. It is ready in a couple of seconds.
3. Choose **MAX64380** in your apps.

Requires 64-bit Windows 10 or 11 (x64). Windows on ARM is not supported. The file is not signed, so SmartScreen may show a warning: "More info" → "Run anyway".

Tested on a single Windows 11 laptop. If something is wrong on your computer, open an [issue](../../issues) and attach the log.

**Offline:** put `raptor_firmware.img` (link below) next to the installer.

**Remove:** Settings → Apps → VG-STC2000 Camera Driver.

**Silent mode:** `VG-STC2000-Cam-Driver.exe install /quiet`, `VG-STC2000-Cam-Driver.exe uninstall /quiet`.

## How it works

The camera has no firmware of its own, only a bootloader (`04e8:2059`). The TV uploads the firmware to its RAM every time. The `StcCam` service does the same: it binds the bootloader to the inbox `winusb.sys`, uploads the firmware, and the camera reappears as a standard UVC device (`04e8:205a`). Nothing is written to the camera permanently, and no kernel driver or test mode is involved.

Three things are fixed for Windows:

- The stock firmware describes MJPEG and H.264 frame rates as a 1–30 fps range with a 100 ns step. The Windows camera service tries to list millions of values, uses gigabytes of memory and crashes. The installer changes the range to 15 or 30 fps.
- The camera also exposes a second, H.264-only device meant for the TV. Apps fail when switching to it, so the service disables it.
- The LED next to the lens went out right after the video started. Now it stays on while the camera is in use and goes off when it is closed.

Log: `C:\Program Files\StcCam\stccam.log`.

## Build

The C# compiler is part of Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The program appears in `release`. `build.ps1 -Preview -Out prev.exe` builds a version that renders all screens to PNG: `prev.exe folder`.

The firmware fixes are in `src/firmware.patch`. To recreate it, put [`raptor_firmware.img`](https://github.com/ondrej-zary/samsung-tvcam-fwloader/blob/91ade6c555ad84fa95e290104a6faad53b5aa891/raptor_firmware.img) into `firmware/` and run:

```powershell
python tools/patch_firmware.py firmware/raptor_firmware.img firmware/raptor_patched.img
```

## Credits and license

The upload protocol comes from [samsung-tvcam-fwloader](https://github.com/ondrej-zary/samsung-tvcam-fwloader) by Ondrej Zary. Code is licensed under [GPL-3.0](LICENSE). The firmware belongs to Samsung and is not part of this project: the installer downloads it from Ondrej Zary's repository, verifies its SHA-256 and patches it on your computer.

Did it help? [Say thanks](https://boosty.to/one.bv).
