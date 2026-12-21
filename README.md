# FrameTrail

<img src="src/app-icon.png" width="80" alt="FrameTrail ikonu">

Windows için Türkçe arayüzlü, yerel ekran kaydı uygulaması. C# / WinForms, .NET 8, NAudio ve FFmpeg kullanır.

## Özellikler

- Monitörün tamamını veya fareyle seçilen alanı MP4 olarak kaydetme.
- Duraklatma ve devam etme; bekleme süresi son videoya eklenmez.
- Mikrofon ve bilgisayar sesini kayıt sırasında bağımsız açıp kapatma.
- Seçimin dışına çizilen çerçeve (tam ekranda gizlenir): hazırken turkuaz, kayıtta kırmızı, duraklatıldığında sarı.
- Kayıt alanının ortasında büyük 3–2–1 geri sayımı.
- Kayıt boyunca ana pencereden kontrol. İkinci monitördeki pencere yerinde kalır.
- **Bitir ve iptal et** ile onaydan sonra geçerli oturumun tüm bölümlerini silme.
- Kayıt klasörü seçimi; varsayılan hedef kullanıcının Videolar klasörüdür.

| Kısayol | İşlem |
| --- | --- |
| Ctrl + Shift + F9 | Duraklat / devam et |
| Ctrl + Shift + F10 | Bitir ve kaydet |

Uygulama açıldığında iki ses kaynağı da kapalıdır. Kayıt sırasında pencereyi kapatırsanız kaydetmeyi, kaydı silmeyi veya kayda dönmeyi seçebilirsiniz. Ana pencere kayıt alanıyla çakışırsa Windows üzerinden kayıttan gizlenir. Bu işlem başarısız olursa pencere küçültülür.

## Derleme ve çalıştırma

Windows üzerinde [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) gerekir.

```powershell
dotnet restore src/FrameTrail.csproj
dotnet build src/FrameTrail.csproj -c Release
dotnet run --project src/FrameTrail.csproj -c Release
```

Kayıt için ayrıca `gdigrab`, `libx264` ve AAC desteği olan bir Windows FFmpeg derlemesi gerekir. [FFmpeg indirme sayfasındaki](https://ffmpeg.org/download.html) Windows seçeneklerinden edinilen `ffmpeg.exe` dosyasını uygulamanın EXE dosyasının yanına koyun veya PATH'e ekleyin. Test edilen FFmpeg sürümü: 8.0.1.

## .NET kurulumu gerektirmeyen taşınabilir sürüm

```powershell
./scripts/publish-portable.ps1
```

Çıktı `dist/FrameTrail-win-x64` klasöründedir. .NET çalışma zamanı bu klasöre dahildir; hedef bilgisayarda ayrıca .NET kurulmaz. FFmpeg'i yukarıdaki şekilde ayrıca ekleyin. Çalıştırmak için `FrameTrail.exe` dosyasını açın ve bütün klasörü birlikte taşıyın.

Bu depo FFmpeg ikili dosyası veya önceki kişisel taşınabilir ZIP paketini dağıtmaz. İndirilebilir bir uygulama sürümü henüz yayımlanmadı.

## Durum ve sınırlamalar

Bu bir ilk geliştirme sürümüdür. Hedef 64 bit Windows 10/11'dir; ana pencereyi kayıttan hariç tutma Windows 10 2004 veya üzerini gerektirir.

- Kontrollü test sesleriyle aç/kapat, sessizlik örnekleri, duraklatma, devam, duraklatılmışken bitirme ve MP4 birleştirme test edildi.
- Geliştirme bilgisayarında iki monitörde çerçevenin kayda yansımadığı doğrulandı.
- Gerçek mikrofon ve bilgisayar sesiyle uçtan uca son test tamamlanamadı; test ortamında ses cihazları `E_HANDLE` hatası verdi.
- Uzun kayıtlar, farklı DPI ayarları ve farklı ses sürücüleri için ek doğrulama gerekir.
- Windows'un varsayılan ses cihazları kullanılır. Cihazı kayıt ortasında değiştirmeyin.
- Sessize alınan bir kaynak, oturum bitene/duraklatılana kadar cihazı açık tutabilir; dosyaya sessizlik yazılır.
- İki ses kaynağı tek ses akışında birleştirilir. Korumalı video içerikleri siyah görünebilir.
- Geçici video ve WAV dosyaları ek disk alanı kullanır. Hata durumunda kurtarma için `.oturum-*` ve `.kayit-*` klasörleri korunur.

## Test

FFmpeg erişilebilirken, etkileşimli Windows masaüstünde:

```powershell
./dist/FrameTrail-win-x64/FrameTrail.exe --test
```

Bu komut kısa **gerçek ekran kayıtları** ve sentetik ses üretir; sonuçları EXE'nin yanındaki `test-recordings` klasörüne yazar. Çalıştırmadan önce ekrandaki hassas içerikleri kapatın. Testler gerçek ses donanımını doğrulamaz. Başarısızlık bilgisi `test-error.txt` içindedir. Görsel test ortamı uygun değilse rapor bunu `NOT VERIFIED` olarak belirtir.

## Gizlilik ve lisans

Uygulama kayıtları yerel diskte işler; kayıtları bir sunucuya yüklemez. Kaynak kod ve bu projeye ait ikon [MIT lisansı](LICENSE) altındadır. NAudio, .NET ve FFmpeg kendi lisanslarına tabidir; bkz. [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
