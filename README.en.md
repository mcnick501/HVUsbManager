# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Give USB devices on a Windows Hyper-V host to your virtual machines — from one simple window.

## ⚠️ Use at your own risk

This program makes real changes to the host: it takes USB disks offline and attaches them to VMs, shares USB devices over the network (TCP 3240), changes firewall rules and creates scheduled tasks that run as SYSTEM.

- Keep a backup of any data on the disks you attach.
- Try it first on a non-critical host or VM.

The software is provided "as is", without warranty of any kind. The author is not liable for data loss, downtime or any other damage resulting from its use. See [LICENSE](LICENSE).

## What it does

- **USB disks and sticks → passthrough.** The disk is taken offline on the host and added to the VM as a SCSI disk. Works with any guest (Windows, Linux, Home Assistant OS) and needs no software inside the VM. The VM can be running.
- **Every other USB device → USB/IP.** License dongles, Zigbee/Z-Wave sticks, serial adapters, etc. are shared over the network with [usbipd-win](https://github.com/dorssel/usbipd-win). The program shows ready-to-copy commands for the VM.
- **Permanent assignments.** Disks are remembered by serial number and go back to the same VM after a restart, a power loss or when you plug them back in — even if the disk numbering changes.
- **Runs in the background.** Optional start with Windows in the tray, automatic refresh when you plug or unplug USB.
- **12 languages** + your own translations.

## Requirements

- Windows Server 2016 / 2019 / 2022 / 2025, or Windows 10/11 Pro/Enterprise with Hyper-V and the Hyper-V Management Tools.
- .NET Framework 4.5 or newer (already included in Windows).
- Administrator rights (the program asks for them by itself).
- For USB/IP only: usbipd-win on the host (the program can install it) and a USB/IP client inside the VM.

## Installation

1. Unzip and run `HVUsbManager.exe`.
2. The first time Windows may block it: right-click → Properties → **Unblock**, or SmartScreen → *More info* → *Run anyway*.
3. When you enable a startup option, the program offers to copy itself to `C:\Program Files\HVUsbManager\` — say **Yes** (recommended for security).

## USB disks (passthrough)

1. Open **USB disks** and select the disk.
2. Choose the VM and click **Attach to VM**.
3. To give it back to the host, click **Detach from VM**. Eject it inside the VM first.

Always detach from the program — if you remove it in Hyper-V Manager, it will be attached again automatically. A disk that is unplugged shows as **Missing**; one that is plugged in but not back in its VM shows as **Pending** with a **Reattach** button.

## Other USB devices (USB/IP)

1. Open **USB/IP devices**. If usbipd-win is missing, click **Install usbipd-win**.
2. Select the device and click **Share**. (Use **Force** only for devices the host keeps busy, e.g. keyboards.)
3. Under **Connect from VM**, choose the VM and Windows or Linux guest, then **Copy commands** and run them inside the VM.
4. **Firewall for this VM only** opens TCP 3240 just for that VM's IP.

**Auto-connect:** select the device and the VM, then click **Auto-connect to [VM]**. For a Windows VM it asks for the VM’s admin credentials (not stored), installs usbip-win2 inside the VM if it is missing (via PowerShell Direct), attaches the device and sets it to reattach at every boot. For a Linux VM it opens an SSH window that does the same.

Share survives a host reboot. The BusId is the physical USB port — if you move the device to another port, share it again.

## Settings

- **Language** — automatic or any of the 12 languages; **Export translation template** for a new one.
- **Start with Windows** — opens hidden in the tray at login, without a UAC prompt.
- **Close to tray** — the X hides the window; exit from the tray icon.
- **Restore after restart or power loss** — a task running as SYSTEM 1 minute after boot, even if nobody logs in.
- **Reattach automatically** — when a saved disk is plugged back in.
- **Start VMs that stayed off** — after the boot restore, starts VMs with an Automatic Start Action that failed to start because their disk was missing.

## Files and command line

| | |
|---|---|
| Settings and saved assignments | `C:\ProgramData\HVUsbManager\config.json` |
| Startup restore log | `C:\ProgramData\HVUsbManager\restore.log` |
| Extra languages | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Scheduled tasks | Task Scheduler → `HVUsbManager` |

- `HVUsbManager.exe --restore` — restore the assignments without a window.
- `HVUsbManager.exe --tray` — start hidden in the tray.
- `HVUsbManager.exe --lang=en` — open in a specific language.
- `HVUsbManager.exe --demo` — try the interface with sample data; nothing is changed.

## Good to know

- Host and VM cannot use a passthrough disk at the same time.
- Home Assistant OS has no USB/IP client; for Zigbee/Z-Wave a network coordinator is usually more reliable.
- If something goes wrong after a reboot, check `restore.log` first.
- Plain USB sticks are usually *removable media*, and Windows does not allow passthrough for them. The program marks them as **Removable** and sends you to USB/IP instead. External USB hard drives and SSDs normally work with passthrough.

## Support ☕

HV USB Manager is free. If it saved you time, you can [buy me a coffee](https://ko-fi.com/nikolaosmakrygennis). Bug reports and ideas are welcome in [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Free to use, also at work — but it may not be sold. See [LICENSE](LICENSE).
