# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Przekazuj urządzenia USB hosta Windows z Hyper-V do maszyn wirtualnych — z jednego prostego okna.

## ⚠️ Używasz na własną odpowiedzialność

Program wprowadza rzeczywiste zmiany na hoście: przełącza dyski USB w tryb offline i przypisuje je do maszyn wirtualnych, udostępnia urządzenia USB przez sieć (TCP 3240), zmienia reguły zapory i tworzy zaplanowane zadania uruchamiane jako SYSTEM.

- Zrób kopię zapasową danych z dysków, które przypisujesz.
- Najpierw wypróbuj go na niekrytycznym hoście lub maszynie wirtualnej.

Oprogramowanie jest dostarczane „tak jak jest”, bez jakiejkolwiek gwarancji. Autor nie ponosi odpowiedzialności za utratę danych, przestoje ani inne szkody wynikające z jego użycia. Zobacz [LICENSE](LICENSE).

## Co robi

- **Dyski i pendrive’y USB → passthrough.** Dysk jest przełączany w tryb offline na hoście i dodawany do VM jako dysk SCSI. Działa z każdym gościem (Windows, Linux, Home Assistant OS) bez oprogramowania w VM. VM może działać.
- **Każde inne urządzenie USB → USB/IP.** Klucze licencyjne, moduły Zigbee/Z-Wave, adaptery szeregowe itp. są udostępniane przez sieć za pomocą [usbipd-win](https://github.com/dorssel/usbipd-win). Program pokazuje gotowe polecenia do skopiowania w VM.
- **Stałe przypisania.** Dyski są rozpoznawane po numerze seryjnym i wracają do tej samej VM po restarcie, zaniku zasilania lub ponownym podłączeniu — nawet jeśli zmieni się numeracja.
- **Działa w tle.** Opcjonalny start z Windows w zasobniku, automatyczne odświeżanie po podłączeniu lub odłączeniu USB.
- **12 języków** + własne tłumaczenia.

## Wymagania

- Windows Server 2016 / 2019 / 2022 / 2025 albo Windows 10/11 Pro/Enterprise z Hyper-V i narzędziami do zarządzania Hyper-V.
- .NET Framework 4.5 lub nowszy (jest już w Windows).
- Uprawnienia Administratora (program sam o nie prosi).
- Tylko dla USB/IP: usbipd-win na hoście (program może go zainstalować) i klient USB/IP w VM.

## Instalacja

1. Rozpakuj i uruchom `HVUsbManager.exe`.
2. Za pierwszym razem Windows może go zablokować: prawy przycisk → Właściwości → **Odblokuj**, albo SmartScreen → *Więcej informacji* → *Uruchom mimo to*.
3. Po włączeniu opcji uruchamiania program zaproponuje skopiowanie się do `C:\Program Files\HVUsbManager\` — wybierz **Tak** (zalecane ze względów bezpieczeństwa).

## Dyski USB (passthrough)

1. Otwórz **Dyski USB** i wybierz dysk.
2. Wybierz VM i kliknij **Podłącz do VM**.
3. Aby oddać go hostowi, kliknij **Odłącz od VM**. Najpierw wysuń go w VM.

Zawsze odłączaj w programie — jeśli usuniesz go w Menedżerze funkcji Hyper-V, zostanie automatycznie podłączony ponownie. Odłączony dysk ma stan **Brak**; podłączony, ale nie w swojej VM — **Oczekuje**, z przyciskiem **Podłącz ponownie**.

## Inne urządzenia USB (USB/IP)

1. Otwórz **Urządzenia USB/IP**. Jeśli brakuje usbipd-win, kliknij **Zainstaluj usbipd-win**.
2. Wybierz urządzenie i kliknij **Share**. (**Force** tylko dla urządzeń zajętych przez host, np. klawiatur.)
3. W sekcji **Połączenie z VM** wybierz VM i gościa Windows lub Linux, kliknij **Kopiuj polecenia** i uruchom je w VM.
4. **Zapora tylko dla tej VM** otwiera TCP 3240 tylko dla IP tej VM.

**Automatyczne podłączenie:** wybierz urządzenie i maszynę wirtualną, a następnie kliknij **Automatyczne podłączenie do [VM]**. W przypadku VM z Windows program prosi o dane administratora VM (nie są zapisywane), instaluje usbip-win2 w VM, jeśli go brak (przez PowerShell Direct), podłącza urządzenie i ustawia ponowne podłączanie przy każdym uruchomieniu. W przypadku VM z Linuksem otwiera okno SSH, które robi to samo.

Share pozostaje po restarcie hosta. BusId to fizyczny port USB — jeśli przełożysz urządzenie do innego portu, udostępnij je ponownie.

## Ustawienia

- **Język** — automatycznie lub jeden z 12; **Eksportuj szablon tłumaczenia** dla nowego.
- **Uruchamiaj z Windows** — otwiera się ukryty w zasobniku po zalogowaniu, bez monitu UAC.
- **Zamykaj do zasobnika** — X ukrywa okno; zamknij z ikony w zasobniku.
- **Przywracaj po restarcie lub zaniku zasilania** — zadanie jako SYSTEM 1 minutę po starcie, nawet bez logowania.
- **Automatycznie podłączaj ponownie** — gdy zapisany dysk zostanie ponownie podłączony.
- **Uruchamiaj VM, które pozostały wyłączone** — po przywróceniu uruchamia VM z Automatic Start Action, które nie wystartowały z powodu braku dysku.

## Pliki i wiersz poleceń

| | |
|---|---|
| Ustawienia i zapisane przypisania | `C:\ProgramData\HVUsbManager\config.json` |
| Dziennik przywracania przy starcie | `C:\ProgramData\HVUsbManager\restore.log` |
| Dodatkowe języki | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Zaplanowane zadania | Harmonogram zadań → `HVUsbManager` |

- `HVUsbManager.exe --restore` — przywróć przypisania bez okna.
- `HVUsbManager.exe --tray` — uruchom ukryty w zasobniku.
- `HVUsbManager.exe --lang=pl` — otwórz w wybranym języku.
- `HVUsbManager.exe --demo` — wypróbuj interfejs na przykładowych danych; nic nie jest zmieniane.

## Warto wiedzieć

- Host i VM nie mogą jednocześnie używać dysku passthrough.
- Home Assistant OS nie ma klienta USB/IP; dla Zigbee/Z-Wave koordynator sieciowy jest zwykle bardziej niezawodny.
- Jeśli po restarcie coś nie działa, najpierw sprawdź `restore.log`.
- Zwykłe pendrive’y to zwykle *nośniki wymienne*, a Windows nie pozwala na ich passthrough. Program oznacza je jako **Wymienny** i kieruje do USB/IP. Zewnętrzne dyski twarde i SSD na USB zwykle działają z passthrough.

## Wsparcie ☕

HV USB Manager jest darmowy. Jeśli zaoszczędził Ci czas, możesz [postawić mi kawę](https://ko-fi.com/nikolaosmakrygennis). Błędy i pomysły zgłaszaj w [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Bezpłatny w użyciu, także w firmie – ale jego sprzedaż jest zabroniona. Zobacz [LICENSE](LICENSE).
