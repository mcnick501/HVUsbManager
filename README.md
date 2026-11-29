# HV USB Manager

**USB passthrough for Hyper-V virtual machines** — USB disks via passthrough, every other USB device (Zigbee/Z-Wave sticks, license dongles, serial adapters, USB sticks) via USB/IP, with assignments that survive restarts and power loss.

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

![HV USB Manager — USB/IP devices](docs/screenshot-usbip.png)

## What it does

- **USB disks & external SSDs → passthrough.** Taken offline on the host and attached to the VM as a SCSI disk. Nothing to install inside the VM.
- **Any other USB device → USB/IP** (via usbipd-win). One **Auto-connect** button installs the client inside the VM if it is missing (Windows via PowerShell Direct, Linux via SSH), attaches the device and makes it reattach at every boot.
- **Permanent assignments.** Everything comes back after a host restart or power loss. Tray mode, 12 languages.

## Quick start

1. Download the latest `HVUsbManager-vX.Y.Z.zip` from **[Releases](https://github.com/mcnick501/HVUsbManager/releases/latest)** and unzip it.
2. Run `HVUsbManager.exe` (it asks for administrator rights by itself).
3. Pick a disk or device → choose the VM.

![HV USB Manager — USB disks](docs/screenshot-disks.png)

> ⚠️ **Use at your own risk.** The program takes USB disks offline, shares USB devices over the network and creates SYSTEM tasks. Keep backups and try it on a non-critical host first. Provided "as is", without warranty — see [LICENSE](LICENSE).

## Documentation

| Language | |
|---|---|
| Ελληνικά | [README.el.md](README.el.md) |
| English | [README.en.md](README.en.md) |
| Deutsch | [README.de.md](README.de.md) |
| Français | [README.fr.md](README.fr.md) |
| Español | [README.es.md](README.es.md) |
| Italiano | [README.it.md](README.it.md) |
| Português | [README.pt.md](README.pt.md) |
| Nederlands | [README.nl.md](README.nl.md) |
| Polski | [README.pl.md](README.pl.md) |
| Türkçe | [README.tr.md](README.tr.md) |
| Română | [README.ro.md](README.ro.md) |
| Русский | [README.ru.md](README.ru.md) |

## Build from source

The code is in [`source/`](source). With the Visual Studio Build Tools (Developer Command Prompt):

```
cd source
csc /target:winexe /win32icon:app.ico /out:HVUsbManager.exe /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll *.cs
```

## Support ☕

HV USB Manager is free, also at work. If it saved you time, you can **[buy me a coffee](https://ko-fi.com/nikolaosmakrygennis)** — it really helps me keep it maintained.

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Free to use, also at work — but it may not be sold. See [LICENSE](LICENSE).
