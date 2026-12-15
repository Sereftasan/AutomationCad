# AutomationCad Kullanım Kılavuzu

AutomationCad, makinelerin elektrik ve pnömatik şemalarını çizer. Her şey basit metin dosyaları (JSON) olarak saklanır; bu sayede bir yapay zekâ asistanı dosyaları okuyabilir, sizin için bütün bir proje oluşturabilir veya mevcut projeyi değiştirebilir. Elle çizebilir, yapay zekâya çizdirebilir veya ikisini birlikte kullanabilirsiniz.

## 1. Ekran

- **Menü satırı** (üstte): menüler; sağ uçta **komut arama** (`Ctrl+Q`: herhangi bir menü komutunun birkaç harfini yazıp Enter'a basın), gösterilen **opsiyon kombinasyonu**, **çizim dili** (dünya simgesi), **koyu tema** düğmesi (ay) ve **ayarlar** (dişli).
- **Simge satırı** (menülerin altında): komutlar simge olarak. Fare bir düğmenin üzerinde durunca adı, kısayol tuşu ve bir satırlık açıklaması görünür. Sağ uçtaki etiket düğmesi (veya satıra sağ tıklama) simgelerin altında adları gösterir.
- **Araç Kutusu** (solda): arama kutusu olan sembol kütüphanesi. Bir sembole çift tıklayın veya sayfaya sürükleyin. **Sık Kullanılanlar** (sembole sağ tıklayın > Sık kullanılanlara ekle) ve **Son Kullanılanlar** (son yerleştirilen 12 sembol) en alttadır.
- **Sayfa sekmeleri** (çizimin üstünde): son gezdiğiniz sayfalar. O sayfaya dönmek için sekmeye tıklayın; × sekmeyi kaldırır (sayfanın kendisi kalır); **+** tüm sayfaları listeler.
- **Özellikler** (sağda): seçili parça küçük bir resmi, etiketi ve yeri (sayfa, sütun, satır) ile; altında alanları (etiket, malzeme, yazı, opsiyon ...). Hiçbir şey seçili değilse sayfayı gösterir.
- **Projeler** (sağda, ikinci sekme): açık projeler. Her projenin altında önce **Opsiyonlar** satırı, sonra sayfaları bulunur. Bir sayfayı göstermek için tıklayın. Vurgulanan proje etkin projedir: menüler, opsiyonlar, çeviriler ve kontroller onun üzerinde çalışır.
- **Opsiyonlar** (sağda, üçüncü sekme): etkin projenin makine varyantları. Başlığında projenin adı yazar.
- **Çeviriler** ve **Doğrulama** (çizimin altında): çizimlerdeki yazıların tüm dillerdeki karşılıkları ve **Projeyi Doğrula** (F8) sonucu; sekmesinde sorun sayısı yazar.
- **Durum çubuğu** (altta): fare konumu, **Yapış** ve **Izgara** düğmeleri, seçili parça sayısı, seçili araç için ipucu, gösterilen opsiyonlar, çizim dili ve yakınlaştırma (− / + veya kaydırıcı).

Her panel sekmesi başka bir kenara veya çizimin altına sürüklenebilir. Panelin kenarındaki ok paneli katlar. Çizimin altındaki panelde bulunan iki oklu düğme alt köşelerin kime ait olacağını belirler: o panele (tüm pencere genişliği, geniş çeviri tablosu için uygundur) veya yan panellere.

**Görünüm > Koyu Tema** (veya menü satırındaki ay) koyu renklere geçer. Ekranda sayfa o zaman açık çizgili koyu bir kâğıttır; yazdırma, PDF ve DXF her zaman normal beyaz kâğıdı kullanır.

Görünür bir şey değiştirmeyen işlemler (kopyalama, kaydetme, sayfa yapıştırma) çizimin altında kısa bir mesajla onaylanır.

## 2. Elle eksiksiz bir proje

1. **Dosya > Yeni Proje...**: adı, klasörü ve dilleri girin.
2. **Sayfa > Sayfa Ekle...**: başlığı ve türü (elektrik, pnömatik, diğer) girin. Her sayfa için tekrarlayın veya sayfaları ilerledikçe ekleyin.
3. **Sembol yerleştirme**: sembolü Araç Kutusu'nda bulun (arama kutusuna yazın), sonra sayfaya sürükleyin; veya çift tıklayıp her kopya için sayfaya tıklayın. `R` döndürür, `M` aynalar, `Esc` yerleştirmeyi bitirir. Cihaz etiketi (`-K1`, `-Q2` ...) kendiliğinden artar; Özellikler'den değiştirebilirsiniz.
4. **Tel çizme**: Tel aracını seçin ve pinden pine tıklayın. Her tıklama bir köşe oluşturur; bir pine tıklamak teli bitirir, çift tıklama veya `Enter` teli herhangi bir yerde (örneğin başka bir telin üzerinde) bitirir. Kırmızı halkalar hiçbir yere bağlı olmayan tel uçlarını gösterir.
5. **Malzemeler**: bir sembolü seçin ve Özellikler'de parça numarasını seçin. Parçalar **Kütüphane > Malzeme Veritabanı...** içinde tutulur. Malzemeyi cihaz başına tek bir sembole verin.
6. **Yazılar**: Yazı aracı, tıklayın, yazın. Çevrilmesi gereken yazılar için bunun yerine Çeviriler panelinden bir anahtarı sayfaya sürükleyin (bölüm 5).
7. **Tel numaraları**: **Araçlar > Tel Numaraları...** numarası olmayan tüm potansiyelleri listeler ve numara önerir. İstediklerinizi işaretleyip Uygula'ya basın.
8. **Kontrol**: **Araçlar > Projeyi Doğrula** (`F8`) sorunları (açık tel uçları, çift etiketler, eksik çeviriler ...) düzeltme düğmeleriyle birlikte listeler.
9. **Yazdırma**: **Dosya > Baskı Önizleme...** sayfaları yazdırılacakları gibi gösterir (yazıcı gerektirmez); **Yazdır...** yazdırır. PDF almak için "Microsoft Print to PDF" yazıcısını seçin. **Dosya > Malzeme Listesini Dışa Aktar (CSV)...** parça listesini yazar.
10. `Ctrl+S` ile **kaydedin**. Her kayıt ayrıca bir sürüm saklar (bölüm 9).

## 3. Çizim ve düzenleme

| İşlem | Nasıl |
|---|---|
| Seçme | parçaya tıklayın; birkaç parça için çevrelerine kutu çizin; `Ctrl+A` hepsini seçer |
| Taşıma | seçimi sürükleyin veya ok tuşlarını kullanın; bağlı teller birlikte gelir |
| Telin bir parçasını taşıma | o parçayı sürükleyin; uçları pinlerinde kalır |
| Tel köşesini değiştirme | teli seçip mavi noktayı sürükleyin (`Ctrl` = serbest hareket) |
| Döndürme / aynalama | `R`, `Shift+R`, `M`, `Shift+M` |
| Kopyala / yapıştır | `Ctrl+C`, `Ctrl+X`, `Ctrl+V` |
| Silme | `Del` |
| Geri al / yinele | `Ctrl+Z`, `Ctrl+Y` |
| Tel veya çizgiden parça kesme | Kırp aracı (`T`): parça kırmızı gösterilir, tıklama onu siler |
| Yakınlaştırma | fare tekerleği; `F` sayfayı sığdırır; sağ veya orta düğme görünümü kaydırır |

- Bir telin üzerine bırakılan sembol teli pinlerinde keser. Telin numarası varsa program parçaların numaralarını sorar.
- Uç uca çizilen teller tek tel olur. Yalnızca kesişen teller bağlı değildir; bağlantıyı bir nokta gösterir.
- **Kendi sembolleriniz**: sembolü çizgilerle çizin, hepsini seçin ve **Düzen > Seçimden Sembol Oluştur...** komutunu kullanın. Bağlantı noktalarını belirlemek için önizlemeye tıklayın. Bir sembolü değiştirmek için: seçin, **Sembolü Parçala**, düzenleyin, aynı kimlikle yeniden oluşturun.

## 4. Sayfalar

- **Sayfayı Kopyala / Sayfayı Yapıştır** (veya proje listesinde `Ctrl+C` / `Ctrl+V`) bir sonraki sayfa numarasıyla kopya oluşturur. Başka bir açık projeye de yapıştırabilirsiniz; sayfanın kullandığı opsiyonlar ve yazılar birlikte gelir.
- **Yukarı / Aşağı Taşı** ve **Sayfaları Yeniden Numarala** sırayı ve numaraları değiştirir.
- **Sayfayı Opsiyon İçin Çoğalt** (yalnızca projede opsiyon varsa) sayfanın aynı numaralı ve harfli bir varyantını oluşturur (005B).
- Aynı anda birkaç proje açık olabilir; etkin yapmak için proje satırına tıklayın.

## 5. Yazılar ve çeviriler

Çizimdeki bir yazının **anahtarı** olabilir. O zaman çizim, seçili çizim dilindeki metni gösterir (menü satırındaki dünya simgesi) ve her metni yalnızca bir kez çevirirsiniz.

- **Ortak** anahtarlar kütüphanede saklanır ve tüm projelerce kullanılır. **Bu proje** anahtarları yalnızca bir projeye aittir.
- Sayfaya yazı koyma: anahtarı Çeviriler panelinden sayfaya sürükleyin veya seçip **Sayfaya yerleştir**'e basın.
- Mevcut bir yazıyı anahtara çevirme: sayfadaki yazıya sağ tıklayın.
- Nerede kullanıldığını görmek için bir anahtar seçin; o sayfayı açmak için bir kullanıma tıklayın.
- Filtreler: Eksik çeviriler, Bu projede kullanılmayan, Başka bir anahtarla aynı metin. **Dil ekle** yeni bir sütun ekler.
- Değişiklikler, paneldeki **Kaydet**'e basana kadar bekletilir.

## 6. Opsiyonlar (makine varyantları)

Tek proje bir makinenin tüm varyantlarını içerir. Opsiyon, makinede olabilen veya olmayan bir şeydir (soğutma ünitesi, tek fazlı besleme).

1. Projenin altındaki **Opsiyonlar** satırına (veya Opsiyonlar sekmesine) tıklayın ve artı düğmesiyle bir opsiyon ekleyin.
2. Opsiyonu seçin ve kaleme (**Düzenle**) basın. Artık çizdiğiniz her şey bu opsiyona aittir ve Sil yalnızca ortak bir parçayı bu opsiyon için kapatır. Bitince kaleme yeniden basın.
3. Veya: sayfada parçaları seçin, sağ tıklayın ve bir opsiyona atayın.
4. Listedeki işaret neyin gösterilip yazdırılacağını belirler. Aynı gruptaki opsiyonlar birbirini dışlar.
5. **Projeyi Doğrula** izin verilen her kombinasyonu kontrol eder. **Opsiyonlar > Gösterilen Kombinasyonu Proje Olarak Dışa Aktar...** bir varyantı opsiyonsuz düz proje olarak yazar.

## 7. Araçlar

- **Projeyi Doğrula** (`F8`): liste siz çalışırken açık kalır. Parçaya gitmek için satıra çift tıklayın. Her sorunun düzeltme düğmeleri vardır; "Tüm güvenli düzeltmeleri uygula" zararsız olanları uygular. Sayfadaki bir düzeltmeyi `Ctrl+Z` geri alır.
- **Tel Numaraları**: numaralar projeyi sürdürür veya sayfa.sayaç (3.1, 3.2) biçimini kullanır. Kısa teller "numara gerekmez" olarak işaretlenebilir.
- Bu araç pencereleri çizimin üzerinde durur. Sağ üstlerindeki düğmeler onları sola, çizimin altına veya sağa sabitler.
- **Bul ve Değiştir** (`Ctrl+F`, Düzen menüsü): bir yazıyı, etiketi, açıklamayı, parça numarasını veya tel numarasını tüm sayfalarda (veya yalnızca bu sayfada) bulur. Bir satırı seçmek parçayı gösterir. **Değiştir** seçili satırları veya tümünü değiştirir; `Ctrl+Z` sayfa sayfa geri alır. Çevrilmiş bir yazı projenin çevirilerinde değiştirilir.
- **Cihazlar** (`Ctrl+D`, Araçlar menüsü): her cihaz açıklaması, parça numarası, üreticisi ve yerleriyle (sayfa.sütun). Etiketi, açıklamayı veya parça numarasını doğrudan tabloda değiştirin: yeni etiket cihazın tüm parçalarına (bobin ve kontaklar) verilir. Bir parçasına gitmek için satıra sağ tıklayın.
- **Cihazları Yeniden Numarala** (Araçlar menüsü veya Cihazlar penceresi): çizim sırasıyla yeni etiketler; ya her harf için bir sayaç (-K1, -K2 ...) ya da sayfa + sayaç (-K3.1, -K3.2 ...). Harfleri seçin; klemensler ve referans okları değişmez. Pencere her değişikliği yapılmadan önce gösterir.
- **Potansiyelin Tamamını Seç** (`Ctrl+Shift+P` veya tele sağ tık): ona bağlı tüm telleri seçer; numarasını, bağladığı cihaz uçlarını ve aynı potansiyelin devam ettiği diğer sayfaları (aynı tel numarası veya referans oku) söyler. Sağ tık menüsü o sayfalara götürür.
- **Devre makroları**: bitmiş bir devreyi seçin (örneğin bir motor yol verme veya bir valf çıkışı) ve **Düzen > Seçimi Makro Olarak Kaydet...**'i kullanın. **Araçlar > Makro Ekle...** (`Ctrl+M`) tüm makroları resimleriyle gösterir ve seçileni fare konumuna koyar; her cihaz yeni bir etiket alır, bir cihazın parçaları (bobin ve kontak) tek etikette kalır. Makrolar kütüphanenin `macros` klasöründeki dosyalardır; böylece her projede kullanılabilirler. Programla iki örnek gelir.
- **Listeden PLC giriş / çıkışları** (Araçlar menüsü): G/Ç listesini Excel'den yapıştırın (adres, açıklama, etiket) veya bir CSV dosyası yükleyin. Program her 8 (veya 16) adres için bir sayfa çizer: referans oklu besleme hatları, sensör veya buton (girişler) ya da valf bobini, lamba veya kontaktör (çıkışlar), saha klemens grubundan bir klemens, adresiyle PLC ucu ve her sütunun altında fonksiyon yazısı. Mitsubishi adresleri sekizlik sayılır (X7, X10). Etiket harfi sembolü seçer (-B sensör, -S buton, -Y valf bobini, -H lamba); sembol sütunu bunu geçersiz kılar.
- **Kablolar**: telleri seçin, sağ tıklayın, **Telleri Kabloya Koy...**: kablo etiketini (-W1) ve damarları girin (1 = soldan sağa 1, 2, 3 ... veya BN,BU,BK gibi bir liste). Her tel bir kablo işareti gösterir (-W1:BN). **Araçlar > Kablolar...** her kablonun tipini, parça numarasını, damar sayısını ve uzunluğunu tutar. **Liste Oluştur** her damarı ve bağladığı cihazları gösteren bir kablo listesi ekler; **Projeyi Doğrula** tanımsız kabloları, eksik damarları, iki kez kullanılan damarı ve kablonun sahip olduğundan fazla damarı bildirir.
- **AutoCAD için DXF**: **Dosya > Sayfayı DXF Olarak Dışa Aktar** veya **Tüm Sayfaları DXF Olarak Dışa Aktar** çizimi çerçeve ve antetle yazar. Semboller etiket ve açıklamaları öznitelik olan bloklara dönüşür; Türkçe harfler korunur.

## 8. Çapraz referanslar ve listeler

- **Çapraz referanslar**: aynı etiketi taşıyan semboller tek bir cihazın parçalarıdır (kontaktör bobini ve kontakları). Program her birinin altında diğerlerinin yerini mavi renkte sayfa.sütun olarak gösterir (`→ 003.2  005.4`). Oraya gitmek için sembole sağ tıklayıp **diğer parçalarına git**'i kullanın. **Görünüm > Çapraz Referansları Göster** bunları kapatır.
- **Referans okları**: bir potansiyel başka sayfada devam ediyorsa teli *Referans: başka sayfada devam eder* sembolünde bitirin ve sonraki sayfada *Referans: başka sayfadan gelir* ile başlatın (Araç Kutusu, References grubu). Özellikler'de ikisine aynı etiketi verin, örneğin `24V`. Her ok, eşinin sayfasını gösterir.
- **Listeler**: **Araçlar > Liste Oluştur...** çizimlerden liste sayfaları yazar: içindekiler (sayfa 000), malzeme listesi, cihaz listesi, klemens listesi ve tel listesi. Bunlar normal sayfalardır: çizimler gibi gösterilir, yazdırılır ve kaydedilir. Çizimleri değiştirdikten sonra **Araçlar > Listeleri Güncelle**'ye (`F9`) basın. Liste sayfalarını elle düzenlemeyin; sonraki güncelleme onları değiştirir.
- **Malzeme içe aktarma**: **Kütüphane > Malzeme İçe Aktar (JSON / CSV)...** bir dosyadan parça ekler. Tabloda `partNo` ve isteğe bağlı `manufacturer`, `group`, `tr`, `en`, `specs`, `stockNo` başlıklı bir başlık satırı olmalıdır. Mevcut parçalar korunur; yalnızca boş alanları doldurulur.
- **Caddy++ projeleri**: dönüştürülen projeler eski çizimlerin sembollerini kendi `symbols` klasöründe tutar; bunlar Araç Kutusu'nda *Caddy* grubunda görünür. **Dosya > Proje Aç...** ile `project.json` dosyasını seçerek açın. Parça numaraları, **Kütüphane > Malzeme İçe Aktar** ile `Import/Caddy-components.json` alındıktan sonra malzeme listesinde bulunur. Bağlantı noktası olmayan çizilmiş bir kutuda biten teller **Projeyi Doğrula** listesinde açık uç olarak görünür; Caddy++'ta da öyle çizilmişlerdi.

## 9. Sürümler

Her kayıt bir sürüm saklar. **Dosya > Sürüm Geçmişi...** bunları gösterir: iki sürümü veya bir sürümü güncel çizimle karşılaştırın (değişiklikler renkli), bir sürümü veya tek bir sayfayı geri yükleyin ya da bir sürümü ayrı proje olarak açın.

## 10. Yapay zekâ ile çalışma

Program bir yapay zekâ ile kendiliğinden konuşmaz. Yapay zekânın ihtiyaç duyduğu her şeyi içeren bir **prompt** (metin) yazar; siz bunu herhangi bir yapay zekâ sohbetine (Claude, ChatGPT ...) yapıştırırsınız ve program yapay zekânın yanıtını geri okur. Siz göndermeden hiçbir şey hiçbir yere gitmez.

### 10.1 Hiç çizmeden eksiksiz bir proje

1. **Yapay Zekâ > Yeni Yapay Zekâ İsteği...** ve **Yeni proje oluştur**'u seçin.
2. Makineyi kendi sözlerinizle, istediğiniz dilde anlatın: besleme, motorlar, valfler, sensörler, PLC, her birinin ne yaptığı, kaç sayfa beklediğiniz. Ne kadar kesin olursa o kadar iyi.
3. **İlgili belgeler** ekleyin (G/Ç listesi, şartname, parça listesi; metin veya CSV dosyaları). Metin dosyaları prompta konur; diğer dosyalar (PDF, resim) için pencere, bunları sohbete kendiniz eklemenizi söyler.
4. **Örnek projeler** altına kendi bitmiş projelerinizden bir iki tane ekleyin. Yapay zekâ tarzınızı bunlardan alır: sayfa düzeni, etiket adları, tel numaraları, yazılar.
5. **Prompt oluştur**'a, sonra **Panoya kopyala**'ya basın. Yapay zekâ sohbetine yapıştırıp gönderin.
6. Yapay zekânın yanıtının tamamını kopyalayın. **Yapay Zekâ > Yapay Zekâ Yanıtını Al...**, yeni boş bir klasör seçin, **Yapıştır**, **Kontrol et**, sonra **Dosyaları yaz**.
7. Proje açılır. **Projeyi Doğrula**'yı (`F8`) çalıştırın ve sayfalara göz atın. Küçük şeyleri elle düzeltmek daha hızlıdır; büyük şeyler için yeni bir istek hazırlayın (10.2).

### 10.2 Bir projeyi yapay zekâ ile değiştirme

1. Projeyi açın. **Yapay Zekâ > Yeni Yapay Zekâ İsteği...** ve **Açık projeyi değiştir / genişlet**'i seçin.
2. Değişikliği anlatın ("002 sayfasına kontaktörlü ve termikli ikinci bir konveyör motoru ekle", "tüm yazıları Almancaya çevir", "ISITMA opsiyonunu ekle ...").
3. Promptu oluşturun, sohbete yapıştırın, yanıtı aynı proje klasörüne alın.
4. Program, içe aktarmadan önce ve sonra birer sürüm saklar ve bunları karşılaştırmayı önerir; böylece yapay zekânın tam olarak neyi değiştirdiğini görürsünüz. Mevcut dosyalar ayrıca bir `_backup` klasörüne kopyalanır.

### 10.3 İyi sonuç için

- Nelerin değişmemesi gerektiğini söyleyin ("001 sayfasına dokunma").
- Yapay zekâdan varsayımlarını listelemesini isteyin; prompt bunu zaten ister. Okuyun.
- Yanıt yarıda kesilirse sohbete "devam et" yazın ve tüm parçaları birlikte içe aktarma penceresine yapıştırın.
- İçe aktarma hata bildirirse hata satırlarını sohbete kopyalayın ve yapay zekâdan o dosyaları düzeltmesini isteyin.
- Büyük projeler: yapay zekânın her şeyi görmesi için "Açık proje (tüm sayfalar)" işaretli kalsın; promptu kısaltmak için "Sembol dosyalarının tamamı" işaretini kaldırın.

### 10.4 Programın nasıl kullanılacağını yapay zekâya sorma

**Yardım > Nasıl yapılacağını yapay zekâya sor...** bu kılavuzu ve açık projenizin kısa bir özetini içeren bir prompt hazırlar. Ne yapmak istediğinizi yazın (veya boş bırakın), promptu kopyalayıp bir yapay zekâ sohbetine yapıştırın. Yapay zekâ bundan sonra AutomationCad rehberi olarak yanıt verir: menüleri ve düğmeleri adım adım, sizin dilinizde söyler; aynı sohbette sormaya devam edebilirsiniz.

## 11. Tuşlar

| Tuş | İşlem |
|---|---|
| `Ctrl+N`, `Ctrl+O`, `Ctrl+S`, `Ctrl+Shift+S` | yeni, aç, kaydet, tümünü kaydet |
| `Ctrl+P` | yazdır |
| `Ctrl+R`, `Ctrl+I` | yapay zekâ isteği, yapay zekâ yanıtını al |
| `Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Del` | seçili parçaları kopyala, kes, yapıştır, sil; proje listesinde sayfaları kopyalar, yapıştırır ve siler |
| `Ctrl+Z`, `Ctrl+Y` (veya `Ctrl+Shift+Z`), `Ctrl+A` | geri al, yinele, tümünü seç |
| `F2` | proje listesinde seçili sayfanın veya projenin özellikleri |
| `F1` | bu kılavuz |
| `F5` | projeyi diskten yeniden yükle |
| `F8` | projeyi doğrula |
| `F9` | oluşturulan listeleri güncelle |
| `Ctrl+F` | bul ve değiştir |
| `Ctrl+D` | cihazlar |
| `Ctrl+M` | devre makrosu ekle |
| `Ctrl+Shift+P` | seçili telin potansiyelinin tamamını seç |
| `R`, `Shift+R`, `M`, `Shift+M` | döndür, aynala, ters çevir |
| `T` | kırp |
| `F` | sayfayı sığdır |
| `Esc` | seçili aracı bitirir; `Enter` teli veya çizgiyi bitirir |
| ok tuşları | seçimi bir ızgara adımı taşır |

## 12. Dosyalar

Proje bir klasördür: `project.json`, `translations.json`, `pages/001.json` ... Kütüphane (semboller, malzeme veritabanı, ortak çeviriler) tüm projelerin paylaştığı ayrı bir klasördür: programın klasöründeki `Library` (**Kütüphane > Kütüphane Klasörünü Aç**). Programın ayarları `_data` klasöründedir; çizimleriniz seçtiğiniz yerde durur - Proje Aç ve Yeni Proje pencereleri projeler klasöründe açılır (`C:\Kaban Files\Şemalar`, **Ayarlar > Projeler Klasörü...**). **Yardım > Dosya Biçimi Açıklaması** her alanı açıklar; yapay zekâya verilen metin de budur. Dosyaları bir metin düzenleyicide düzenleyebilirsiniz; `F5` yeniden yükler.
