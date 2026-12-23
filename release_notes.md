## 🚀 Stokendra v7.6.3

### 🛠️ Notlar Sekmesi Seçim Düzeltmesi (Hotfix)
- **Orijinal Seçim Yapısı Korunarak Tekli Seçimi Bırakma:** `NotesView.axaml` orijinal temiz yapısına döndürüldü. Avalonia `ListBox` üzerindeki `Ctrl+Click` ve `Shift+Click` çoklu seçim davranışına hiç müdahale etmeden, yalnızca zaten seçili olan tek nota (veya tik kutusuna) tekrar tıklandığında `PointerReleased` sonrasında seçimin güvenle bırakılması (`UnselectAll`) sağlandı.
- **Kart Arası Boşluk & Sol Sütun Tıklama Düzeltmesi:** Not kartlarının sol tarafındaki ayrı `Border` olay yakalayıcısı ve kartlar arası boşluğa tıklanınca çoklu seçimin sıfırlanması sorunu giderildi.

### 📦 v7.6.2 ile Gelen Başlıca Özellikler
- **Alt Kart Silinirken Başka Alt Karta Devretme (`DeleteStockCardWindow`):** Silinen alt kartların tüm geçmiş hareketlerini başka bir alt karta atomik olarak devretme, bağlı alt kartı olan üst kartlar için silme uyarısı ve düzenlemede kart tipi kilidi.
- **Yatay Rapor Grafikleri & Rehber Düzeltmeleri:** Raporlar sekmesinde kesilmeyen yatay eksenli çubuk grafik etiketleri, yenilenen `⚡ Toplu Stok Hareketi` simgesi ve temizlenen Rehber içerikleri.
- **PBKDF2-SHA512 Korumalı Kurtarma Kodu:** Kurtarma şifresinin diskte ve veritabanında düz metin bırakılmadan 600.000 iterasyonlu PBKDF2-SHA512 ile şifreli saklanması.

### ✅ Doğrulama
- Gerçek yönlendirilmiş işaretçi olaylarıyla (`PointerPressed` / `PointerReleased` & pointer capture) doğrulanan Notlar seçim testi dahil tüm **178/178** birim ve entegrasyon testi (.NET 10) hatasız geçti.
