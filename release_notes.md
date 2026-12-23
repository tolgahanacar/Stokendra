## 🚀 Stokendra v7.6.2

### 📦 Stok Kartları & İlişki Yönetimi
- **Alt Kart Silinirken Başka Alt Karta Devretme (`DeleteStockCardWindow`):** Alt stok kartları silinirken tüm geçmiş stok giriş/çıkış hareketlerini arama destekli hedef listesinden seçilen başka bir alt karta tek adımda atomik olarak devretme özelliği eklendi. Devredilen tüm kayıtlar Stok Hareketleri ve Raporlar ekranlarında yeni alt kartın kodu ve adıyla görünür.
- **Üst Kart Silme Uyarısı:** Bağlı alt kartı bulunan bir üst kart silinmek istendiğinde silme onayı sormadan doğrudan bağlı alt kart sayısını belirten açıklayıcı uyarı gösterilir.
- **Düzenlemede Kart Tipi Kilidi:** Mevcut stok kartları düzenlenirken ilişkisel tutarlılığın korunması için **Kart Tipi** (Alt Kart / Üst Kart) alanı kilitlendi; üst kart isim güncellemeleri bağlı tüm alt kartlara anında yansır.

### 🎨 Arayüz & Kullanılabilirlik İyileştirmeleri
- **Raporlar Yatay Çubuk Grafik Etiketleri:** Raporlar sekmesindeki tüketim çubuk grafiğinin alt etiketleri `-45°` eğik görünümden çıkarılıp `0°` yatay hizalamaya alındı; `CRG725/CE285A` gibi birleşik/uzun stok kodları kesilmeden okunacak şekilde akıllı satır sarma uygulandı.
- **Notlar Esnek Seçim Bırakma:** Notlar sekmesinde Ctrl/Shift çoklu seçimi ve çift tıkla düzenleme korunarak, tik (`CheckBox`) kutusuna tıklandığında veya tek seçili nota tekrar tıklandığında seçimin bırakılması sağlandı.
- **Rehber & İkon Güncellemeleri:** Rehber sekmesinde rakamların yanında bozuk glif oluşturan `U+20E3` numara karakterleri temizlenip tüm rehber içerikleri yenilendi; **Toplu Stok Hareketi** buton simgesi `⚡` olarak güncellendi.

### 🔐 Güvenlik & Mimari Sıkılaştırmalar
- **PBKDF2-SHA512 Korumalı Kurtarma Şifresi:** Kurtarma kodu diskte (`ayarlar.json`) ve veritabanında (`AppConfig`) düz metin bırakılmadan **600.000 iterasyonlu PBKDF2-HMAC-SHA512** + 128-bit rastgele tuz ile şifreli saklama yapısına geçirildi.
- **Altyapı & Ölçeklenebilirlik:** Tekli modal pencerelere doğrudan oturum rol korumaları (`RBAC`) eklendi; Stok Hareketleri dışa aktarma/yazdırmadaki 50.000 satır sınırı sayfalı akışla kaldırıldı; `BackupService` senkron sayfalama akışına geçirildi; `DataEvents` zayıf referans (`WeakReference`) yönetimine alındı ve Ayarlar'a varsayılan veritabanı yoluna sıfırlama seçeneği eklendi.

### ✅ Doğrulama
- Yeni çapraz etki, kart devri, kriptografi ve arayüz testleri dahil tüm **178/178** otomatik birim ve entegrasyon testi (.NET 10) hatasız geçti.
