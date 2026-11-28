# HV USB Manager

USB passthrough for Hyper-V virtual machines — disks via passthrough, every other USB device via USB/IP, with permanent assignments that survive restarts and power loss.

> ⚠️ **Use at your own risk.** The program takes USB disks offline, shares USB devices over the network and creates SYSTEM tasks. Keep backups and try it on a non-critical host first. Provided "as is", without warranty — see [LICENSE](LICENSE).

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

**Quick start:** unzip → run `HVUsbManager.exe` → pick a disk or device → choose the VM.

**Build from source:** the code is in [`source/`](source). With the Visual Studio Build Tools (Developer Command Prompt):

```
cd source
csc /target:winexe /win32icon:app.ico /out:HVUsbManager.exe /r:System.Web.Extensions.dll /r:System.ServiceProcess.dll *.cs
```

☕ HV USB Manager is free — if it saved you time, [buy me a coffee](https://ko-fi.com/nikolaosmakrygennis).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Free to use, also at work — but it may not be sold. See [LICENSE](LICENSE).
