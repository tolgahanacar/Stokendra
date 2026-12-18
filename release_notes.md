## 🚀 Stokendra v7.6.1

### 🗄️ Veritabanı Şeması (v16) & Veri Takibi İyileştirmeleri
- **Stok Kartları Oluşturma ve Güncelleme Tarihi (`CreatedAt` & `UpdatedAt`) Takibi:** `StockCards` tablosundaki oluşturma ve son güncellenme zaman damgaları aktif hale getirildi. Tekli/toplu stok kartı ekleme işlemlerinde her iki tarih otomatik kaydedilir; düzenleme işlemlerinde orijinal `CreatedAt` korunarak `UpdatedAt` güncellenir ve tam Excel yedeklerine (`StokKartlari.xlsx`) dahil edilir.
- **Şema v16 Temizliği (`ServiceRecords.Description` & `Notes.Date`):**
  - `ServiceRecords` tablosundaki kullanılmayan eski `Description` sütunu (varsa eski açıklama verileri `Issue` alanına aktarılarak veri kaybı olmadan) şemadan ve okuma sorgularından kaldırıldı.
  - `Notes` tablosundaki eski `Date` sütunu ve `IX_Notes_Date` indeksi (varsa eski tarih verileri `CreatedAt` alanına korunarak) şemadan, modelden ve repository sorgularından temizlendi.

### 🎨 Arayüz & Test Altyapısı
- **Stok Kartları Tablo Düzeni:** `StockCardsView` ekranındaki **Stok Adı** sütun genişliği (`2*` → `1.25*`) diğer sütunlarla daha dengeli bir görünüm sağlayacak şekilde daraltıldı.
- **Süreç Bazlı Test İzolasyonu:** `[ModuleInitializer]` tabanlı `TestProcessSandbox` ile tüm birim/entegrasyon testlerinin gerçek `%LOCALAPPDATA%\Stokendra` dizininden tamamen yalıtılması sağlandı.

### ✅ Doğrulama
- Yeni V15 → V16 şema migrasyonu ve tarih takibi testleri dahil tüm **169/169** otomatik birim ve entegrasyon testi (.NET 10) hatasız geçti.
