# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Gib USB-Geräte eines Windows-Hyper-V-Hosts an deine virtuellen Maschinen weiter — aus einem einfachen Fenster.

## ⚠️ Nutzung auf eigene Gefahr

Das Programm nimmt echte Änderungen am Host vor: Es schaltet USB-Datenträger offline und weist sie VMs zu, gibt USB-Geräte über das Netzwerk frei (TCP 3240), ändert Firewall-Regeln und legt geplante Aufgaben an, die als SYSTEM laufen.

- Sichern Sie die Daten auf den Datenträgern, die Sie zuweisen.
- Testen Sie es zuerst auf einem unkritischen Host oder einer unkritischen VM.

Die Software wird „wie besehen“ ohne jegliche Gewährleistung bereitgestellt. Der Autor haftet nicht für Datenverlust, Ausfallzeiten oder sonstige Schäden durch ihre Nutzung. Siehe [LICENSE](LICENSE).

## Was es macht

- **USB-Datenträger und Sticks → Passthrough.** Der Datenträger wird auf dem Host offline geschaltet und der VM als SCSI-Datenträger hinzugefügt. Funktioniert mit jedem Gast (Windows, Linux, Home Assistant OS) ohne Software in der VM. Die VM darf laufen.
- **Alle anderen USB-Geräte → USB/IP.** Lizenz-Dongles, Zigbee/Z-Wave-Sticks, serielle Adapter usw. werden über das Netzwerk mit [usbipd-win](https://github.com/dorssel/usbipd-win) freigegeben. Das Programm zeigt fertige Befehle für die VM.
- **Dauerhafte Zuordnungen.** Datenträger werden an ihrer Seriennummer erkannt und kehren nach Neustart, Stromausfall oder erneutem Anschließen in dieselbe VM zurück — auch wenn sich die Nummerierung ändert.
- **Läuft im Hintergrund.** Optional Start mit Windows im Infobereich, automatische Aktualisierung beim An- und Abstecken.
- **12 Sprachen** + eigene Übersetzungen.

## Voraussetzungen

- Windows Server 2016 / 2019 / 2022 / 2025 oder Windows 10/11 Pro/Enterprise mit Hyper-V und den Hyper-V-Verwaltungstools.
- .NET Framework 4.5 oder neuer (in Windows enthalten).
- Administratorrechte (das Programm fordert sie selbst an).
- Nur für USB/IP: usbipd-win auf dem Host (das Programm kann es installieren) und ein USB/IP-Client in der VM.

## Installation

1. Entpacken und `HVUsbManager.exe` starten.
2. Beim ersten Mal blockiert Windows es eventuell: Rechtsklick → Eigenschaften → **Zulassen**, oder SmartScreen → *Weitere Informationen* → *Trotzdem ausführen*.
3. Wenn du eine Startoption aktivierst, bietet das Programm an, sich nach `C:\Program Files\HVUsbManager\` zu kopieren — wähle **Ja** (aus Sicherheitsgründen empfohlen).

## USB-Datenträger (Passthrough)

1. Öffne **USB-Datenträger** und wähle den Datenträger.
2. Wähle die VM und klicke auf **Mit VM verbinden**.
3. Um ihn dem Host zurückzugeben, klicke auf **Von VM trennen**. Wirf ihn vorher in der VM aus.

Trenne immer über das Programm — entfernst du ihn im Hyper-V-Manager, wird er automatisch wieder verbunden. Ein abgesteckter Datenträger erscheint als **Fehlt**; einer, der angesteckt, aber nicht in seiner VM ist, als **Ausstehend** mit der Schaltfläche **Erneut verbinden**.

## Andere USB-Geräte (USB/IP)

1. Öffne **USB/IP-Geräte**. Fehlt usbipd-win, klicke auf **usbipd-win installieren**.
2. Wähle das Gerät und klicke auf **Share**. (**Force** nur für Geräte, die der Host belegt, z. B. Tastaturen.)
3. Unter **Verbindung aus der VM** die VM und Windows- oder Linux-Gast wählen, **Befehle kopieren** und in der VM ausführen.
4. **Firewall nur für diese VM** öffnet TCP 3240 nur für die IP dieser VM.

**Automatisch verbinden:** Gerät und VM auswählen und auf **Automatisch mit [VM] verbinden** klicken. Bei einer Windows-VM werden Administrator-Anmeldedaten der VM abgefragt (nicht gespeichert), usbip-win2 wird bei Bedarf in der VM installiert (über PowerShell Direct), das Gerät wird verbunden und bei jedem Start erneut verbunden. Bei einer Linux-VM öffnet sich ein SSH-Fenster, das dasselbe erledigt.

Die Freigabe bleibt nach einem Neustart des Hosts erhalten. Die BusId ist der physische USB-Anschluss — steckst du das Gerät um, gib es erneut frei.

## Einstellungen

- **Sprache** — automatisch oder eine der 12 Sprachen; **Übersetzungsvorlage exportieren** für eine neue.
- **Mit Windows starten** — startet beim Anmelden versteckt im Infobereich, ohne UAC-Abfrage.
- **In den Infobereich schließen** — das X blendet das Fenster aus; Beenden über das Symbol.
- **Wiederherstellung nach Neustart oder Stromausfall** — Aufgabe als SYSTEM 1 Minute nach dem Start, auch ohne Anmeldung.
- **Automatisch neu verbinden** — wenn ein gespeicherter Datenträger wieder angesteckt wird.
- **VMs starten, die aus geblieben sind** — startet nach der Wiederherstellung VMs mit automatischer Startaktion, die wegen des fehlenden Datenträgers nicht gestartet sind.

## Dateien und Befehlszeile

| | |
|---|---|
| Einstellungen und gespeicherte Zuordnungen | `C:\ProgramData\HVUsbManager\config.json` |
| Protokoll der Wiederherstellung beim Start | `C:\ProgramData\HVUsbManager\restore.log` |
| Zusätzliche Sprachen | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Geplante Aufgaben | Aufgabenplanung → `HVUsbManager` |

- `HVUsbManager.exe --restore` — Zuordnungen ohne Fenster wiederherstellen.
- `HVUsbManager.exe --tray` — versteckt im Infobereich starten.
- `HVUsbManager.exe --lang=de` — in einer bestimmten Sprache öffnen.
- `HVUsbManager.exe --demo` — Oberfläche mit Beispieldaten testen; nichts wird geändert.

## Gut zu wissen

- Host und VM können einen Passthrough-Datenträger nicht gleichzeitig nutzen.
- Home Assistant OS hat keinen USB/IP-Client; für Zigbee/Z-Wave ist ein Netzwerk-Koordinator meist zuverlässiger.
- Wenn nach einem Neustart etwas nicht stimmt, zuerst `restore.log` prüfen.
- Einfache USB-Sticks sind meist *Wechseldatenträger*, und Windows erlaubt für sie kein Passthrough. Das Programm markiert sie als **Wechselmedium** und verweist auf USB/IP. Externe USB-Festplatten und SSDs funktionieren normalerweise mit Passthrough.

## Unterstützung ☕

HV USB Manager ist kostenlos. Wenn es Ihnen Zeit gespart hat, können Sie mir [einen Kaffee spendieren](https://ko-fi.com/nikolaosmakrygennis). Fehlerberichte und Ideen gerne unter [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Kostenlos nutzbar, auch beruflich – der Verkauf ist jedoch nicht erlaubt. Siehe [LICENSE](LICENSE).
