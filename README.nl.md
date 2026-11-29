# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Geef USB-apparaten van een Windows Hyper-V-host door aan je virtuele machines — vanuit één eenvoudig venster.

## ⚠️ Gebruik op eigen risico

Het programma voert echte wijzigingen uit op de host: het zet USB-schijven offline en wijst ze toe aan VM’s, deelt USB-apparaten via het netwerk (TCP 3240), wijzigt firewallregels en maakt geplande taken aan die als SYSTEM draaien.

- Maak een back-up van de gegevens op de schijven die u toewijst.
- Probeer het eerst op een niet-kritieke host of VM.

De software wordt geleverd „zoals hij is”, zonder enige garantie. De auteur is niet aansprakelijk voor gegevensverlies, uitval of andere schade door het gebruik ervan. Zie [LICENSE](LICENSE).

## Wat het doet

- **USB-schijven en sticks → passthrough.** De schijf wordt op de host offline gezet en als SCSI-schijf aan de VM toegevoegd. Werkt met elke gast (Windows, Linux, Home Assistant OS) zonder software in de VM. De VM mag draaien.
- **Alle andere USB-apparaten → USB/IP.** Licentiedongles, Zigbee/Z-Wave-sticks, seriële adapters enz. worden via het netwerk gedeeld met [usbipd-win](https://github.com/dorssel/usbipd-win). Het programma toont kant-en-klare opdrachten voor de VM.
- **Permanente toewijzingen.** Schijven worden herkend aan hun serienummer en gaan terug naar dezelfde VM na een herstart, stroomuitval of opnieuw aansluiten — ook als de nummering verandert.
- **Draait op de achtergrond.** Optioneel starten met Windows in het systeemvak, automatisch vernieuwen bij het aansluiten of loskoppelen van USB.
- **12 talen** + eigen vertalingen.

## Vereisten

- Windows Server 2016 / 2019 / 2022 / 2025, of Windows 10/11 Pro/Enterprise met Hyper-V en de Hyper-V-beheerprogramma’s.
- .NET Framework 4.5 of nieuwer (zit al in Windows).
- Administratorrechten (het programma vraagt ze zelf).
- Alleen voor USB/IP: usbipd-win op de host (het programma kan het installeren) en een USB/IP-client in de VM.

## Installatie

1. Pak uit en start `HVUsbManager.exe`.
2. De eerste keer kan Windows het blokkeren: rechtsklik → Eigenschappen → **Blokkering opheffen**, of SmartScreen → *Meer informatie* → *Toch uitvoeren*.
3. Als je een opstartoptie inschakelt, biedt het programma aan zich naar `C:\Program Files\HVUsbManager\` te kopiëren — kies **Ja** (aanbevolen voor de veiligheid).

## USB-schijven (passthrough)

1. Open **USB-schijven** en selecteer de schijf.
2. Kies de VM en klik op **Koppelen aan VM**.
3. Om hem terug te geven aan de host, klik op **Loskoppelen van VM**. Werp hem eerst uit in de VM.

Koppel altijd los via het programma — verwijder je hem in Hyper-V-beheer, dan wordt hij automatisch opnieuw gekoppeld. Een losgekoppelde schijf verschijnt als **Ontbreekt**; een aangesloten schijf die niet in zijn VM zit als **In afwachting**, met de knop **Opnieuw koppelen**.

## Andere USB-apparaten (USB/IP)

1. Open **USB/IP-apparaten**. Ontbreekt usbipd-win, klik dan op **usbipd-win installeren**.
2. Selecteer het apparaat en klik op **Share**. (**Force** alleen voor apparaten die de host vasthoudt, bijv. toetsenborden.)
3. Kies onder **Verbinding vanuit de VM** de VM en Windows- of Linux-gast, klik op **Opdrachten kopiëren** en voer ze uit in de VM.
4. **Firewall alleen voor deze VM** opent TCP 3240 alleen voor het IP van die VM.

**Automatisch koppelen:** kies het apparaat en de VM en klik op **Automatisch koppelen aan [VM]**. Bij een Windows-VM worden beheerdersgegevens van de VM gevraagd (niet opgeslagen), wordt usbip-win2 in de VM geïnstalleerd als het ontbreekt (via PowerShell Direct), wordt het apparaat gekoppeld en bij elke start opnieuw gekoppeld. Bij een Linux-VM opent een SSH-venster dat hetzelfde doet.

Share blijft behouden na een herstart van de host. De BusId is de fysieke USB-poort — verplaats je het apparaat naar een andere poort, deel het dan opnieuw.

## Instellingen

- **Taal** — automatisch of een van de 12 talen; **Vertaalsjabloon exporteren** voor een nieuwe.
- **Starten met Windows** — opent verborgen in het systeemvak bij het aanmelden, zonder UAC-vraag.
- **Sluiten naar systeemvak** — het X verbergt het venster; afsluiten via het pictogram.
- **Herstellen na herstart of stroomuitval** — taak als SYSTEM 1 minuut na het opstarten, ook zonder aanmelding.
- **Automatisch opnieuw koppelen** — wanneer een opgeslagen schijf weer wordt aangesloten.
- **VM’s starten die uit zijn gebleven** — start na het herstel VM’s met een automatische startactie die niet zijn gestart omdat hun schijf ontbrak.

## Bestanden en opdrachtregel

| | |
|---|---|
| Instellingen en opgeslagen toewijzingen | `C:\ProgramData\HVUsbManager\config.json` |
| Logboek van het herstel bij opstarten | `C:\ProgramData\HVUsbManager\restore.log` |
| Extra talen | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Geplande taken | Taakplanner → `HVUsbManager` |

- `HVUsbManager.exe --restore` — toewijzingen herstellen zonder venster.
- `HVUsbManager.exe --tray` — verborgen starten in het systeemvak.
- `HVUsbManager.exe --lang=nl` — openen in een bepaalde taal.
- `HVUsbManager.exe --demo` — de interface proberen met voorbeeldgegevens; er wordt niets gewijzigd.

## Goed om te weten

- Host en VM kunnen een passthrough-schijf niet tegelijk gebruiken.
- Home Assistant OS heeft geen USB/IP-client; voor Zigbee/Z-Wave is een netwerkcoördinator meestal betrouwbaarder.
- Gaat er na een herstart iets mis, kijk dan eerst in `restore.log`.
- Gewone USB-sticks zijn meestal *verwisselbare media* en Windows staat daarvoor geen passthrough toe. Het programma markeert ze als **Verwisselbaar** en verwijst je naar USB/IP. Externe USB-harde schijven en SSD’s werken normaal gesproken wel met passthrough.

## Steun ☕

HV USB Manager is gratis. Heeft het u tijd bespaard, dan kunt u [een koffie voor me kopen](https://ko-fi.com/nikolaosmakrygennis). Bugs en ideeën via [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Gratis te gebruiken, ook zakelijk – maar verkopen is niet toegestaan. Zie [LICENSE](LICENSE).
