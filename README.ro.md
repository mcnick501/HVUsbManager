# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Dați dispozitivele USB ale unui host Windows cu Hyper-V mașinilor virtuale — dintr-o singură fereastră simplă.

## ⚠️ Utilizare pe propria răspundere

Programul face modificări reale pe gazdă: trece discurile USB offline și le atribuie VM-urilor, partajează dispozitive USB prin rețea (TCP 3240), modifică reguli de firewall și creează activități programate care rulează ca SYSTEM.

- Faceți o copie de rezervă a datelor de pe discurile pe care le atribuiți.
- Încercați-l mai întâi pe o gazdă sau un VM necritic.

Software-ul este furnizat „ca atare”, fără nicio garanție. Autorul nu răspunde pentru pierderi de date, întreruperi sau alte daune rezultate din utilizarea lui. Vedeți [LICENSE](LICENSE).

## Ce face

- **Discuri și stick-uri USB → passthrough.** Discul este pus offline pe host și adăugat în VM ca disc SCSI. Funcționează cu orice oaspete (Windows, Linux, Home Assistant OS), fără software în VM. VM poate rula.
- **Orice alt dispozitiv USB → USB/IP.** Dongle-uri de licență, stick-uri Zigbee/Z-Wave, adaptoare seriale etc. sunt partajate prin rețea cu [usbipd-win](https://github.com/dorssel/usbipd-win). Programul afișează comenzi gata de copiat pentru VM.
- **Atribuiri permanente.** Discurile sunt recunoscute după numărul de serie și revin în aceeași VM după repornire, pană de curent sau reconectare — chiar dacă numerotarea se schimbă.
- **Rulează în fundal.** Pornire opțională cu Windows în zona de notificare, reîmprospătare automată când conectați sau deconectați USB.
- **12 limbi** + traduceri proprii.

## Cerințe

- Windows Server 2016 / 2019 / 2022 / 2025 sau Windows 10/11 Pro/Enterprise cu Hyper-V și instrumentele de gestionare Hyper-V.
- .NET Framework 4.5 sau mai nou (inclus deja în Windows).
- Drepturi de Administrator (programul le cere singur).
- Doar pentru USB/IP: usbipd-win pe host (programul îl poate instala) și un client USB/IP în VM.

## Instalare

1. Dezarhivați și rulați `HVUsbManager.exe`.
2. Prima dată Windows îl poate bloca: clic dreapta → Proprietăți → **Deblocare**, sau SmartScreen → *Mai multe informații* → *Rulează oricum*.
3. Când activați o opțiune de pornire, programul se oferă să se copieze în `C:\Program Files\HVUsbManager\` — alegeți **Da** (recomandat pentru securitate).

## Discuri USB (passthrough)

1. Deschideți **Discuri USB** și selectați discul.
2. Alegeți VM și apăsați **Conectează la VM**.
3. Pentru a-l returna hostului, apăsați **Deconectează de la VM**. Scoateți-l mai întâi din VM.

Deconectați întotdeauna din program — dacă îl eliminați din Hyper-V Manager, va fi reconectat automat. Un disc deconectat apare ca **Lipsă**; unul conectat, dar nu în VM-ul său, apare ca **În așteptare**, cu butonul **Reconectează**.

## Alte dispozitive USB (USB/IP)

1. Deschideți **Dispozitive USB/IP**. Dacă lipsește usbipd-win, apăsați **Instalează usbipd-win**.
2. Selectați dispozitivul și apăsați **Share**. (**Force** doar pentru dispozitive ținute de host, ex. tastaturi.)
3. La **Conectare din VM** alegeți VM și oaspetele Windows sau Linux, apăsați **Copiază comenzile** și rulați-le în VM.
4. **Firewall doar pentru această VM** deschide TCP 3240 doar pentru IP-ul acelei VM.

**Conectare automată:** alege dispozitivul și VM-ul, apoi apasă **Conectare automată la [VM]**. Pentru un VM Windows cere datele unui administrator al VM-ului (nu sunt salvate), instalează usbip-win2 în VM dacă lipsește (prin PowerShell Direct), conectează dispozitivul și îl setează să se reconecteze la fiecare pornire. Pentru un VM Linux deschide o fereastră SSH care face același lucru.

Share rămâne după repornirea hostului. BusId este portul USB fizic — dacă mutați dispozitivul în alt port, partajați-l din nou.

## Setări

- **Limbă** — automat sau una dintre cele 12; **Exportă șablonul de traducere** pentru una nouă.
- **Pornește cu Windows** — se deschide ascuns în zona de notificare la autentificare, fără solicitare UAC.
- **Închide în zona de notificare** — X ascunde fereastra; ieșire din pictogramă.
- **Restaurează după repornire sau pană de curent** — activitate ca SYSTEM la 1 minut după pornire, chiar fără autentificare.
- **Reconectează automat** — când un disc salvat este reintrodus.
- **Pornește VM-urile rămase oprite** — după restaurare, pornește VM-urile cu Automatic Start Action care nu au pornit din cauza discului lipsă.

## Fișiere și linie de comandă

| | |
|---|---|
| Setări și atribuiri salvate | `C:\ProgramData\HVUsbManager\config.json` |
| Jurnalul restaurării la pornire | `C:\ProgramData\HVUsbManager\restore.log` |
| Limbi suplimentare | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Activități programate | Task Scheduler → `HVUsbManager` |

- `HVUsbManager.exe --restore` — restaurează atribuirile fără fereastră.
- `HVUsbManager.exe --tray` — pornește ascuns în zona de notificare.
- `HVUsbManager.exe --lang=ro` — deschide într-o anumită limbă.
- `HVUsbManager.exe --demo` — încercați interfața cu date de exemplu; nu se modifică nimic.

## Bine de știut

- Hostul și VM nu pot folosi simultan un disc passthrough.
- Home Assistant OS nu are client USB/IP; pentru Zigbee/Z-Wave un coordonator de rețea este de obicei mai fiabil.
- Dacă ceva nu merge după o repornire, verificați mai întâi `restore.log`.
- Stick-urile USB obișnuite sunt de obicei *medii amovibile*, iar Windows nu permite passthrough pentru ele. Programul le marchează ca **Amovibil** și te trimite la USB/IP. Hard diskurile și SSD-urile USB externe funcționează de obicei cu passthrough.

## Sprijin ☕

HV USB Manager este gratuit. Dacă v-a economisit timp, îmi puteți [oferi o cafea](https://ko-fi.com/nikolaosmakrygennis). Erori și idei în [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Utilizare gratuită, inclusiv la locul de muncă, dar vânzarea lui nu este permisă. Vedeți [LICENSE](LICENSE).
