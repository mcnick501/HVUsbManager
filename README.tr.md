# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Windows Hyper-V host’undaki USB cihazlarını sanal makinelerinize verin — tek ve basit bir pencereden.

## ⚠️ Kullanım sorumluluğu size aittir

Program ana makinede gerçek değişiklikler yapar: USB diskleri çevrimdışı yapıp VM’lere atar, USB cihazlarını ağ üzerinden paylaşır (TCP 3240), güvenlik duvarı kurallarını değiştirir ve SYSTEM olarak çalışan zamanlanmış görevler oluşturur.

- Atadığınız disklerdeki verilerin yedeğini alın.
- Önce kritik olmayan bir ana makinede veya VM’de deneyin.

Yazılım hiçbir garanti olmaksızın “olduğu gibi” sunulur. Yazar, kullanımından doğan veri kaybı, kesinti veya diğer zararlardan sorumlu değildir. Bkz. [LICENSE](LICENSE).

## Ne yapar

- **USB diskler ve bellekler → passthrough.** Disk host’ta çevrimdışı yapılır ve VM’e SCSI disk olarak eklenir. Her konukla (Windows, Linux, Home Assistant OS) çalışır, VM içinde yazılım gerekmez. VM çalışıyor olabilir.
- **Diğer tüm USB cihazları → USB/IP.** Lisans dongle’ları, Zigbee/Z-Wave bellekleri, seri adaptörler vb. [usbipd-win](https://github.com/dorssel/usbipd-win) ile ağ üzerinden paylaşılır. Program VM için kopyalanmaya hazır komutlar gösterir.
- **Kalıcı atamalar.** Diskler seri numarasıyla tanınır ve yeniden başlatma, elektrik kesintisi veya yeniden takma sonrasında aynı VM’e döner — numaralandırma değişse bile.
- **Arka planda çalışır.** İsteğe bağlı olarak Windows ile tepside başlar, USB takıp çıkardığınızda otomatik yenilenir.
- **12 dil** + kendi çevirileriniz.

## Gereksinimler

- Windows Server 2016 / 2019 / 2022 / 2025 veya Hyper-V ve Hyper-V Yönetim Araçları yüklü Windows 10/11 Pro/Enterprise.
- .NET Framework 4.5 veya üzeri (Windows’ta zaten var).
- Yönetici yetkisi (program kendisi ister).
- Yalnızca USB/IP için: host’ta usbipd-win (program yükleyebilir) ve VM içinde bir USB/IP istemcisi.

## Kurulum

1. Arşivi açın ve `HVUsbManager.exe`’yi çalıştırın.
2. İlk seferde Windows engelleyebilir: sağ tık → Özellikler → **Engellemeyi kaldır**, ya da SmartScreen → *Ek bilgi* → *Yine de çalıştır*.
3. Bir başlangıç seçeneğini açtığınızda program kendini `C:\Program Files\HVUsbManager\` klasörüne kopyalamayı önerir — **Evet** deyin (güvenlik için önerilir).

## USB diskler (passthrough)

1. **USB diskler** sayfasını açın ve diski seçin.
2. VM’i seçin ve **VM’e bağla**’ya tıklayın.
3. Host’a geri vermek için **VM’den ayır**’a tıklayın. Önce VM içinde çıkarın.

Her zaman program üzerinden ayırın — Hyper-V Yöneticisi’nden kaldırırsanız otomatik olarak yeniden bağlanır. Takılı olmayan disk **Eksik**, takılı ama VM’inde olmayan disk **Bekliyor** olarak görünür ve **Yeniden bağla** düğmesi çıkar.

## Diğer USB cihazları (USB/IP)

1. **USB/IP cihazları** sayfasını açın. usbipd-win yoksa **usbipd-win yükle**’ye tıklayın.
2. Cihazı seçin ve **Share**’e tıklayın. (**Force** yalnızca host’un tuttuğu cihazlar için, ör. klavyeler.)
3. **VM’den bağlantı** bölümünde VM’i ve Windows veya Linux konuğu seçin, **Komutları kopyala**’ya tıklayın ve VM içinde çalıştırın.
4. **Yalnızca bu VM için güvenlik duvarı**, TCP 3240’ı sadece o VM’in IP’sine açar.

**Otomatik bağlama:** cihazı ve VM’yi seçip **[VM] için otomatik bağlan** düğmesine tıklayın. Windows VM için VM’nin yönetici bilgilerini ister (kaydedilmez), eksikse usbip-win2’yi VM’ye kurar (PowerShell Direct ile), cihazı bağlar ve her açılışta yeniden bağlanacak şekilde ayarlar. Linux VM için aynı işi yapan bir SSH penceresi açar.

Share, host yeniden başlatılsa da kalır. BusId fiziksel USB portudur — cihazı başka porta takarsanız yeniden paylaşın.

## Ayarlar

- **Dil** — otomatik veya 12 dilden biri; yeni dil için **Çeviri şablonunu dışa aktar**.
- **Windows ile başlat** — oturum açınca UAC sorusu olmadan tepside gizli açılır.
- **Tepsiye kapat** — X pencereyi gizler; çıkış tepsi simgesinden.
- **Yeniden başlatma veya elektrik kesintisinden sonra geri yükle** — açılıştan 1 dakika sonra SYSTEM olarak çalışan görev, kimse oturum açmasa da.
- **Otomatik yeniden bağla** — kayıtlı bir disk yeniden takıldığında.
- **Kapalı kalan VM’leri başlat** — geri yüklemeden sonra, diski eksik olduğu için başlamayan ve Automatic Start Action’ı olan VM’leri başlatır.

## Dosyalar ve komut satırı

| | |
|---|---|
| Ayarlar ve kayıtlı atamalar | `C:\ProgramData\HVUsbManager\config.json` |
| Açılış geri yükleme günlüğü | `C:\ProgramData\HVUsbManager\restore.log` |
| Ek diller | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Zamanlanmış görevler | Görev Zamanlayıcı → `HVUsbManager` |

- `HVUsbManager.exe --restore` — atamaları pencere açmadan geri yükle.
- `HVUsbManager.exe --tray` — tepside gizli başlat.
- `HVUsbManager.exe --lang=tr` — belirli bir dilde aç.
- `HVUsbManager.exe --demo` — arayüzü örnek verilerle dene; hiçbir şey değişmez.

## Bilmekte fayda var

- Host ve VM bir passthrough diski aynı anda kullanamaz.
- Home Assistant OS’ta USB/IP istemcisi yoktur; Zigbee/Z-Wave için ağ koordinatörü genellikle daha güvenilirdir.
- Yeniden başlatmadan sonra bir sorun olursa önce `restore.log`’a bakın.
- Sıradan USB bellekler genellikle *çıkarılabilir medyadır* ve Windows bunlar için passthrough’a izin vermez. Program bunları **Çıkarılabilir** olarak işaretler ve sizi USB/IP’ye yönlendirir. Harici USB sabit diskler ve SSD’ler normalde passthrough ile çalışır.

## Destek ☕

HV USB Manager ücretsizdir. Size zaman kazandırdıysa [bana bir kahve ısmarlayabilirsiniz](https://ko-fi.com/nikolaosmakrygennis). Hata bildirimleri ve fikirler için [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
İş yerinde de dahil ücretsiz kullanılabilir, ancak satılması yasaktır. Bkz. [LICENSE](LICENSE).
