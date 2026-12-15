## 🚀 Stokendra v7.6.0

### ⚡ Mimari, Performans & Derleme İyileştirmeleri
- **Tüm Görünümlerde %100 Derlenmiş XAML Bağlamaları (`Compiled Bindings`):** Kök düzeyde yansıtma (reflection) bağlaması kullanan 19 görünüm dahil olmak üzere tüm 25 AXAML pencere ve sayfası derleme zamanı tip güvenli `x:DataType` bağlamalarına geçirildi.
- **Release Paketi Sadeleştirmesi:** `Avalonia.Diagnostics` geliştirici tanı bileşenleri yalnızca `Debug` derlemesiyle sınırlandırılarak üretim (`Release`) kurulum paketi hafifletildi.
- **`SearchIndex<T>` Bellek İçi Arama Motoru Entegrasyonu:** `BulkMovementViewModel` ve `GuideViewModel` aramaları; Türkçe karakter (`İ/i`, `I/ı`), çoklu kelime kesişimi ve alt kod/ayırıcı parçalama (örn. `"7235 siyah"` → `"TK-7235"`) destekli $O(1)$ önek indeksine geçirildi.
- **Veritabanı Başlangıç Tohumlama İyileştirmesi:** Yeni veritabanı ilklendirmesinde varsayılan yönetici PBKDF2-SHA512 (600.000 iterasyon) üretimi süreç bazında tekilleştirilerek otomatik test paketi yürütme süresi **%60+ hızlandırıldı**.

### 🛡️ Veri Tutarlılığı & Yetki Sertleştirmeleri
- **Tekilleştirilmiş Düşük Stok (`LowStockThreshold`) Hesabı:** `StockCard.IsLowStock` özelliği dinamik `AppSettings.LowStockThreshold` ayarına bağlandı; Gösterge Paneli (`ReportRepository`) sorgusunda tükenen (`<= 0`) stokların düşük stok sayısına mükerrer dahil edilmesi giderilerek Mevcut Stoklar ekranı özetiyle birebir eşitlendi.
- **Komut Seviyesi Rol İzolasyonu (`EnsureCanEditForSession`):** Departman yönetimi, Ayarlar veritabanı bakım/yedekleme araçları ve toplu hareket/düzenleme komutlarının tamamına standart kullanıcı (`user`) oturumu korumaları eklendi.
- **`StockMovement.ClearDepartment()` Desteği:** Avalonia `DataGrid` hücre geri dönüşüm korumasını bozmadan departman alanının programatik olarak temizlenebilmesi sağlandı.

### ✅ Doğrulama
- Tüm **167/167** otomatik birim ve entegrasyon testi (.NET 10) hatasız geçti.
