# Dosya Gezgini

Dosya Gezgini, Windows için hafif ve sekmeli bir dosya yöneticisidir.

## Ne İşe Yarar
Dosya Gezgini, Windows'un kendi Dosya Gezgini'ne hızlı ve sekmeli bir alternatiftir: dosyalara göz atmak, klasörler arasında gezinmek ve yerel dosyaları yönetmek için tasarlanmıştır.

---

## Program Özellikleri

- **📑 Sekmeli gezinme**: birden fazla klasörü ayrı sekmelerde aynı anda açın.
- **🚀 Çok hızlı**: klasör okuma ve dosya listeleme en hızlı biçimde yapılır.
- **🌙 Koyu arayüz**: göz yormayan, sade koyu tema.
- **📦 Tek dosya**: kurulum gerektirmeyen taşınabilir program.
- **🗜️ Arşivler klasör gibi**: ZIP, RAR ve 7z dosyalarını (kendinden açılan `.exe` arşivleri dahil) önce çıkarmadan açın.
- **🖼️ Zengin küçük resimler**: resimler, videolar ve mp3 / flac / m4a dosyalarına gömülü albüm kapakları; yüklenemeyen küçük resim kendiliğinden yeniden denenir.
- **⚡ Hızlı başlangıç**: Windows ile arka planda başlar, bir klasör anında açılır; Ayarlar'dan kapatılabilir.
- **💬 Altyazı simgesi**: `.srt`, `.ass`, `.ssa`, `.sub`, `.vtt` dosyaları, yanındaki videonun küçük resmiyle aynı boyut ve hizada kendi SRT simgesiyle gösterilir.
- **🎨 Windows 10 / 11 görünümü**: Windows sürümünüze ve vurgu renginize uyar.

---

## Ekran Görüntüleri

![Önizleme](docs/screenshots/main-window.png)

---

## Nasıl Kullanılır

1. Dosya Gezgini'ni başlatın.
2. Sekmelerle birden fazla klasörü aynı anda açın.
3. Gezinin, kopyalayın, taşıyın ya da dosyaları yönetin.

---

## İndirme ve Kurulum

1. [Releases](https://github.com/mudoss/Dosya-Gezgini/releases) sayfasından `Dosya.Gezgini-Setup.exe` (kurulum) ya da `Dosya.Gezgini.zip` (taşınabilir kopya) indirin.
2. İlk çalıştırmada Dosya Gezgini, klasörler için seçilebilir bir dosya yöneticisi olarak kaydedilir.
3. Windows Gezgini'ne dönmek için `unregister.bat` dosyasını çalıştırın (`Dosya Gezgini.exe --unregister`); otomatik başlangıç kaydı da silinir.
4. Windows 10 ve Windows 11'de çalışır — gereken .NET Framework 4.x Windows ile birlikte gelir.

Ayarlar `%APPDATA%\Dosya Gezgini\ayarlar.ini` dosyasında tutulur.

---

## Klavye Kısayolları

| Tuşlar | İşlem |
|---|---|
| `Ctrl+T` | Yeni sekme |
| `Ctrl+W` | Sekmeyi kapat |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Sonraki / önceki sekme |
| `Ctrl+1..9` | Numaralı sekmeye git |
| `Ctrl+Shift+T` | Kapatılan sekmeyi geri aç |
| `Alt+Left` / `Alt+Right` / `Alt+Up` | Geri / ileri / üst klasör |
| `Backspace` | Bir üst klasör |
| `F2` | Yeniden adlandır (çoklu seçimde toplu) |
| `Del` / `Shift+Del` | Geri Dönüşüm Kutusu'na / kalıcı sil |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Kopyala / kes / yapıştır |
| `Ctrl+L` | Adres çubuğu |
| `Ctrl+F` | Süzgeç |
| `Ctrl+Shift+N` | Yeni klasör |
| `F5` | Yenile |
| `Alt+Enter` | Özellikler |
| Farenin geri / ileri tuşları | Geri / ileri |

---

## Lisans

Dosya Gezgini **PolyForm Noncommercial License 1.0.0** ile lisanslıdır — bkz. [LICENSE](LICENSE) veya <https://polyformproject.org/licenses/noncommercial/1.0.0>.

- **İzin verilen:** kişisel ve diğer ticari olmayan kullanım (inceleme, hobi projeleri, özel eğlence, araştırma, ticari olmayan kuruluşlar).
- **Yasak:** ticari kullanım, ticari dağıtım ve programın satılması.

Copyright (c) 2026 mudoss. Ticari lisans için yazarla iletişime geçin.
