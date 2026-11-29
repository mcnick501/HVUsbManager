# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Assegna i dispositivi USB di un host Windows Hyper-V alle tue macchine virtuali — da un’unica finestra semplice.

## ⚠️ Uso a proprio rischio

Il programma apporta modifiche reali all’host: mette offline i dischi USB e li assegna alle VM, condivide dispositivi USB in rete (TCP 3240), modifica le regole del firewall e crea attività pianificate eseguite come SYSTEM.

- Fate un backup dei dati sui dischi che assegnate.
- Provatelo prima su un host o una VM non critici.

Il software è fornito «così com’è», senza alcuna garanzia. L’autore non è responsabile per perdita di dati, interruzioni o altri danni derivanti dal suo utilizzo. Vedere [LICENSE](LICENSE).

## Cosa fa

- **Dischi e chiavette USB → passthrough.** Il disco viene messo offline sull’host e aggiunto alla VM come disco SCSI. Funziona con qualsiasi guest (Windows, Linux, Home Assistant OS) senza software nella VM. La VM può essere accesa.
- **Ogni altro dispositivo USB → USB/IP.** Chiavi di licenza, chiavette Zigbee/Z-Wave, adattatori seriali ecc. vengono condivisi via rete con [usbipd-win](https://github.com/dorssel/usbipd-win). Il programma mostra i comandi pronti da copiare nella VM.
- **Assegnazioni permanenti.** I dischi sono riconosciuti dal numero di serie e tornano nella stessa VM dopo un riavvio, un’interruzione di corrente o quando li ricolleghi — anche se la numerazione cambia.
- **Funziona in background.** Avvio facoltativo con Windows nell’area di notifica, aggiornamento automatico quando colleghi o scolleghi una USB.
- **12 lingue** + traduzioni personalizzate.

## Requisiti

- Windows Server 2016 / 2019 / 2022 / 2025, oppure Windows 10/11 Pro/Enterprise con Hyper-V e gli strumenti di gestione Hyper-V.
- .NET Framework 4.5 o successivo (già incluso in Windows).
- Privilegi di Amministratore (il programma li richiede da solo).
- Solo per USB/IP: usbipd-win sull’host (il programma può installarlo) e un client USB/IP nella VM.

## Installazione

1. Decomprimi ed esegui `HVUsbManager.exe`.
2. La prima volta Windows potrebbe bloccarlo: tasto destro → Proprietà → **Annulla blocco**, oppure SmartScreen → *Ulteriori informazioni* → *Esegui comunque*.
3. Quando attivi un’opzione di avvio, il programma propone di copiarsi in `C:\Program Files\HVUsbManager\` — rispondi **Sì** (consigliato per la sicurezza).

## Dischi USB (passthrough)

1. Apri **Dischi USB** e seleziona il disco.
2. Scegli la VM e premi **Collega alla VM**.
3. Per restituirlo all’host, premi **Scollega dalla VM**. Prima espellilo nella VM.

Scollega sempre dal programma — se lo rimuovi da Hyper-V Manager, verrà ricollegato automaticamente. Un disco scollegato appare come **Assente**; uno collegato ma non nella sua VM appare come **In sospeso**, con il pulsante **Ricollega**.

## Altri dispositivi USB (USB/IP)

1. Apri **Dispositivi USB/IP**. Se manca usbipd-win, premi **Installa usbipd-win**.
2. Seleziona il dispositivo e premi **Share**. (**Force** solo per dispositivi trattenuti dall’host, es. tastiere.)
3. In **Connessione dalla VM** scegli la VM e il guest Windows o Linux, premi **Copia comandi** ed eseguili nella VM.
4. **Firewall solo per questa VM** apre TCP 3240 solo per l’IP di quella VM.

**Collegamento automatico:** seleziona il dispositivo e la VM e premi **Collegamento automatico a [VM]**. Per una VM Windows chiede le credenziali di amministratore della VM (non salvate), installa usbip-win2 nella VM se manca (tramite PowerShell Direct), collega il dispositivo e lo imposta per ricollegarsi a ogni avvio. Per una VM Linux apre una finestra SSH che fa lo stesso.

Lo Share resta dopo il riavvio dell’host. Il BusId è la porta USB fisica — se sposti il dispositivo su un’altra porta, condividilo di nuovo.

## Impostazioni

- **Lingua** — automatica o una delle 12; **Esporta modello di traduzione** per una nuova.
- **Avvia con Windows** — si apre nascosto nell’area di notifica all’accesso, senza richiesta UAC.
- **Chiudi nell’area di notifica** — la X nasconde la finestra; esci dall’icona.
- **Ripristina dopo riavvio o interruzione di corrente** — attività come SYSTEM 1 minuto dopo l’avvio, anche senza accesso.
- **Ricollega automaticamente** — quando un disco salvato viene reinserito.
- **Avvia le VM rimaste spente** — dopo il ripristino, avvia le VM con azione di avvio automatico che non sono partite perché mancava il disco.

## File e riga di comando

| | |
|---|---|
| Impostazioni e assegnazioni salvate | `C:\ProgramData\HVUsbManager\config.json` |
| Registro del ripristino all’avvio | `C:\ProgramData\HVUsbManager\restore.log` |
| Lingue aggiuntive | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Attività pianificate | Utilità di pianificazione → `HVUsbManager` |

- `HVUsbManager.exe --restore` — ripristina le assegnazioni senza finestra.
- `HVUsbManager.exe --tray` — avvia nascosto nell’area di notifica.
- `HVUsbManager.exe --lang=it` — apri in una lingua specifica.
- `HVUsbManager.exe --demo` — prova l’interfaccia con dati di esempio; non viene modificato nulla.

## Da sapere

- Host e VM non possono usare un disco passthrough contemporaneamente.
- Home Assistant OS non ha un client USB/IP; per Zigbee/Z-Wave un coordinatore di rete è di solito più affidabile.
- Se qualcosa non va dopo un riavvio, controlla prima `restore.log`.
- Le normali chiavette USB sono di solito *supporti rimovibili* e Windows non consente il passthrough per esse. Il programma le segna come **Rimovibile** e ti indirizza a USB/IP. I dischi rigidi e gli SSD USB esterni di norma funzionano con il passthrough.

## Supporto ☕

HV USB Manager è gratuito. Se vi ha fatto risparmiare tempo, potete [offrirmi un caffè](https://ko-fi.com/nikolaosmakrygennis). Bug e idee su [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Uso gratuito, anche in azienda, ma non ne è consentita la vendita. Vedere [LICENSE](LICENSE).
