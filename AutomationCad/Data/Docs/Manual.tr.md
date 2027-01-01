# AutomationCad Kullanım Kılavuzu

AutomationCad, makinelerin elektrik ve pnömatik şemalarını çizer. Her şey basit metin dosyaları (JSON) olarak saklanır; bu sayede bir AI asistanı dosyaları okuyabilir, sizin için bütün bir proje oluşturabilir veya mevcut projeyi değiştirebilir. Elle çizebilir, AI'a çizdirebilir veya ikisini birlikte kullanabilirsiniz.

## 1. Ekran

Pencere Automation Suite ile aynı düzendedir: üstte tek satır, solda sayfa listesi, yanında sayfa.

- **Üst satır**: menüler; sonra projenin komutları simge olarak (yeni, aç, kaydet, geri al, yinele, bul, cihazlar, tel numaraları, çeviriler, listeler, kontrol, AI, dışa aktar, yazdır, sürümler, kılavuz); sonra **komut arama** (`Ctrl+Q`: herhangi bir menü komutunun birkaç harfini yazıp Enter'a basın), **açık / koyu renkler** (ay) ve **ayarlar** (dişli). Fare bir simgenin üzerinde durunca adı, tuşu ve bir satırlık açıklaması görünür.
- **Sayfa listesi** (solda): **Ana Sayfa**, **Çizim**, **Cihazlar**, **Giriş / Çıkışlar**, **Tel Numaraları**, **Çeviriler**, **Sorunlar** (`Ctrl+1` ile `Ctrl+7` arası) ve **AI İsteği**. Sorunlar ve Çeviriler'in yanındaki sayı kalan işlerdir. `Ctrl+B` listeyi yalnız simgelere daraltır.
- **Projeler** (listenin altında): açık projeler, her birinin **Opsiyonlar** satırı ve sayfaları. Çizmek için bir sayfaya tıklayın. Vurgulanan proje etkin projedir: menüler, opsiyonlar, çeviriler ve kontroller onun üzerinde çalışır.
- **Ana Sayfa**: projenin özeti - sayıları (sayfa, cihaz, sorun, çevrilecek yazı, parça numarasız cihaz), sıradaki işler düğmeli kartlar olarak, son sürümler ve diğer projeleriniz.
- **Çizim**: son gezdiğiniz sayfaların sekmeleri (× sekmeyi kaldırır, **+** bütün sayfaları listeler; `PageUp` / `PageDown` ile gezmek tek sekme kullanır, değiştirdiğiniz ya da sekmesine tıkladığınız sayfa kendi sekmesinde kalır), altında **çizim araçları**, sağ uçta gösterilen **opsiyon kombinasyonu** ve **çizim dili**.
- **Malzemeler** (sağda): arama kutulu, gruplara ayrılmış kütüphane. Kapattığınız grup sonraki açılışta da kapalı kalır; tümünü kapatmak ya da açmak için bir gruba sağ tıklayın. Birkaç yönde gereken malzeme her yön için bir kez, sürüklemeye hazır durur: *Klemens, dikey*, *Klemens, yatay*, *Klemens, köprü sağ üst* ... Seçilen malzeme listenin altında büyük gösterilir; parça numaraları ve bağlantı olarak projede kaç kez kullanıldığı altındadır: tıklayınca yerleri listelenir, önce bu proje, sonra öncekiler. Buradaki bir yere tıklayınca sayfası açılır; önceki bir projedeki yer, çiziminizin yanında bir pencerede, malzeme ve telleri işaretli olarak gösterilir: **İşaretlenenleri kopyala** ya da **Tüm sayfayı kopyala**, sonra çiziminizde `Ctrl+V`. Çift tıklayın ya da sayfaya sürükleyin. **Düzenle...** onu değiştirir (1.4). **Sık Kullanılanlar** listenin en üstünde, **Son Kullanılanlar** en altındadır. Listenin üstündeki yıldız, seçili malzemeyi sık kullanılanlara ya da doğrudan kendi **grubunuza** (*Motor yol vericiler*, *PLC kartları* ...) ekler; yeni grup için **Sık Kullanılanlar** üzerine sağ tıklayın. Malzemeyi gruba sürükleyin, grubu başka yere sürükleyin; `Alt+Yukarı` / `Alt+Aşağı` yerini değiştirir, `F2` grubun adını değiştirir, `Del` malzemeyi çıkarır. Grubu silmek malzemelerini silmez; arama grubu adıyla da bulur.
- **Özellikler** (sağda, altta): seçili parça küçük resmi, etiketi, yeri ve alanlarıyla. Hiçbir şey seçili değilse sayfayı ve özelliklerinin düğmesini gösterir. **Opsiyonlar** (Malzemeler'in yanındaki sekme): etkin projenin makine varyantları.
- **Durum çubuğu** (altta): fare konumu, **Yapış** ve **Izgara** düğmeleri, seçili parça sayısı, araç için ipucu, çizim dili ve yakınlaştırma.

Tablolar (Cihazlar, Giriş / Çıkışlar, Tel Numaraları, Çeviriler, Sorunlar) tam sayfa açılır, düğmeleri başlığın yanındadır; sağ üstlerindeki **Çizimin yanında** aynı tabloyu çizimin altına koyar, orada çizdiklerinizi kendiliğinden izler. Çizerken `F8`, `Ctrl+D` ve simgeler onları doğrudan orada açar. Bir satıra çift tıklamak parçayı sayfasında gösterir.

Her panel sekmesi başka bir kenara veya çizimin altına sürüklenebilir; kenarındaki ok paneli katlar. 

**Daha çok yer, daha az yakınlaştırma.** Soldaki listenin üstündeki ok (`Ctrl+B`) onu simgelere daraltır. **Tam ekran** (`F11` ya da çizim araçlarının sağ ucundaki düğme) sayfaya tüm ekranı verir, üstünde yalnız çizim araçları kalır; oradaki **Malzeme** malzemeleri sayfanın yanına getirir ve yeniden kaldırır; `Esc` ya da `F11` geri döner. `W` sayfayı pencere genişliğine getirir, `F` tamamını gösterir, `Z` tüm sayfadan farenin yerinde son çalıştığınız yakınlığa ve geri geçer. `PageUp` / `PageDown` ya da çizim araçlarındaki oklu iki sayfa simgesi önceki / sonraki sayfayı aynı yer ve yakınlıkta gösterir; aralarındaki numaraya tıklamak tüm sayfaları listeler. (Yanlarındaki düz oklar gezdiğiniz yerler arasında geri ve ileri gider.) *Görünüm > Tekerlek Sayfayı Kaydırsın* ile tekerlek kaydırır, `Ctrl`+tekerlek yakınlaştırır (PDF okuyucudaki gibi).

Koyu renklerde sayfa açık çizgili koyu bir kâğıttır; yazdırma, PDF ve DXF her zaman normal beyaz kâğıdı kullanır. Görünür bir şey değiştirmeyen işlemler (kopyalama, kaydetme, sayfa yapıştırma) çizimin altında kısa bir mesajla onaylanır.

### 1.1 Malzemenin penceresi

Herhangi bir malzemeye **çift tıklayın** (ya da seçip `Enter`'a basın): etiketi, ne olduğuyla birlikte parça numarası, açıklaması ve opsiyonu tek pencerede. Yeni etiket cihazın diğer parçalarına da verilir (bir rölenin hangi sayfada olursa olsun kontakları; etiketin yanındaki tik yerlerini söyler). Başka bir cihazın etiketini yazarsanız yalnız bu parça ona geçer. Geri alma sayfa sayfadır. Bir **tele** çift tıklamak numarasını sorar. Numara tel boyunca yazılır, dikey telin yanında dikey; sağ tık > **Numara Tel Boyunca** ya da penceresindeki tik onu yatay yazar.

Bir **yazıya** çift tıklamak onu açar: her dildeki hâli, boyutu, dönüşü, opsiyonu (`Ctrl+Enter` Tamam demektir). Birkaç yerde geçen bir yazı yalnız burada değişir; hepsinde değişsin isterseniz *diğer yerlerde de* tikini koyun. Yazı aracı yeni bir yazı için aynı pencereyi açar. **Antet**e çift tıklamak proje özelliklerini, bir çizgi ya da çerçeveye çift tıklamak onun özelliklerini açar.

**Kesik çizgiler:** bir tele, çizgiye ya da çerçeveye sağ tıklayın > **Çizgi Türü**: düz, kesik, kesik noktalı (topraklama telleri) ya da noktalı. Özellikler'de de vardır (*Style*).

**Bağlantı noktaları** (çizim araçlarındaki düğme): telin malzemeye bağlı olduğu yerde mavi nokta, hiçbir şey bağlı olmayan yerde halka. Fareyle birinin üzerinde durun, telinin nereye gittiğini söyler: *25L1 → E21:L*. Kağıtta ve PDF'te göze batmazlar: telden biraz kalın bir nokta, küçük gri bir halka (yazdırma penceresindeki **Bağlantı noktaları** ile kapatılır); klemenslerini daire olarak gösteren cihazlara ikinci bir işaret konmaz.

**Teli olmayan klemens kırmızıdır:** **Açık uçlar** açıkken (çizim araçları) dairesi kırmızı dolar, Sorunlar sayfasında da malzeme için bir satır çıkar. Çoğu zaman boş kalanlar kırmızı olmaz: yedek girişler ve kontaklar, ağ soketleri. Diğerleri için malzemeye sağ tıklayın > **Bilerek Boş Bırakılan**; kırmızı bir daha gelmez. Kağıtta hiç görünmez.

Nokta, bağlantının tel listesinde ve makinenin bağlantı dosyasında olduğu anlamına gelir: tel bir noktada bittiğinde ya da üzerinden geçtiğinde bağlıdır. Yalnızca bağlı **görünen** yer - noktasının ya da başka bir telin yarım milimetre yanında biten bir tel, kesik bir tel - sayfada **turuncu daire** ile, Sorunlar sayfasında (`F8`) düzeltmesiyle birlikte görünür; teli bir malzemeye ulaşmadan açıkta biten PLC giriş ve çıkışları da öyle. Malzemenin penceresi (çift tıklama) aynı bilgiyi bütün noktaları için **Bağlı olduğu yer** sütununda verir.

Bir PLC kartı, sürücü ya da invertör **tek malzemedir**: çerçevesi, adlarıyla klemensleri ve yazılarının yerleri (her girişin görevi, sürücünün modeli, eksen) bir aradadır. Penceresinde parça numarasının altında durur: her klemens bir satır, her dil bir sütun. `Ctrl+C` ve `Ctrl+V` yazıları Excel'e götürür ve geri getirir: çok satırlı bir yazı tek hücrede kalır, bütün satırlar hangi sırada olursa olsun kendi klemensini bulur. Programın her tablosunda aynıdır (Cihazlar, Giriş / Çıkışlar, Çeviriler, Kablolar ...): düzenlenemeyen hücreler değişmez, sayfada yapıştırılan blok tek adımda geri alınır. Kart taşınınca hepsi birlikte taşınır; bağlantı noktaları telleri tutar.

**Malzemenin kablo renkleri ve yazıları.** Bir enkoderin ya da sensörün kablo renkleri, bir sigortanın akım değeri, bir valfin görevi malzemeye aittir ve onunla birlikte taşınır. Penceresinde her bağlantı noktasının bir satırı vardır; **Kablo rengi** altına tıklayınca renkler açılır. Çizim onları tellerin yanına kendi dilinde yazar; klemens, tel ve kablo listelerinde de görünürler. Bir yazıyı başka yere almak için yalnız yazıyı sürükleyin. Bağsız bir yazı, sağ tık > **... malzemesine ekle** ile malzemenin olur.

**Etiketin altındaki değer.** Sigortanın 10A'i, motorun 1.5kW'ı, güç kaynağının 24VDC 10A'i, direncin 40 ohm / 100W'ı: malzemeye çift tıklayın ve etiketinin altındaki satıra yazın. Yalnız bir şey girilince görünür, her yerde farklı olabilir, etiketle birlikte taşınır ve çizimin yanında boş yer arar. Bu tür malzemenin projede olan değerleri önerilir. Özelliklerdeki **Değer** birkaç malzemeye birden yazar. **Düzenle...** penceresindeki **Değer** satırı, bu tür malzemede adının ne olduğunu söyler (Anma akımı, Güç); boş: değeri yok.

**Telin numarası ve açıklaması.** Tele çift tıklayın: numarası, açıklaması (örn. 2.5 mm²), kablosu ve damarı. İki yazı da tele aittir: tel başka yoldan geçince yanında kalırlar. Numarayı sürükleyince tel boyunca kayar veya karşı tarafa geçer. Pencere, numaranın nerede kullanıldığını ve sıradaki boş numarayı gösterir.

**Besleme hatları.** **Sayfa boyunca besleme hattı**nı (Malzemeler > Bağlantı) istediğiniz yüksekliğe sürükleyin: adını projedekilerden seçin (20, 21, L+; birkaçı birkaç hat yapar), hat soldan sağ uca uzanır. Okları kendiliğinden gelir ve gider: önceki bir sayfada aynı hat varsa solda, sonraki bir sayfada varsa sağda. Hattı üzerindekilerle birlikte yukarı aşağı sürükleyin, kısaltmak için ucunu sürükleyin. Var olan bir tel için: sağ tık > **Besleme hattı yap...**.

**PLC rayda.** Malzemeler > PLC hattı kartları resim olarak gösterir. Birini diğerinin yanına bırakın: ona yapışır. İkisinin arasına bırakın (mavi çubuk yerini gösterir): sağdakiler yer açar. Çekilen ya da silinen kart boşluk bırakmaz. Teller birlikte gelir. Yeni kart, giriş / çıkış sayfalarındaki aynı modelin etiketini alır; etiketin yanındaki numara oraya götürür.

**Stok listesi.** Kütüphane > Stok Listesi... (ya da malzemenin penceresinde parça numarasının yanındaki düğme) parçaları kelimelerle bulur: `40A 230VAC`, `FX5-16EX`, `55774`. Doldurmak ya da yenilemek için ERP'de veya Excel'de kod ve adı kopyalayıp **Listeyi yapıştır**a basın; üretici kodu addan okunur, tabloda düzeltilebilir. Malzeme listesi stok kodunu gösterir. Dosya bu bilgisayarda `_data\Stock.csv`; GitHub'da değildir.

Eski çizimlerin hatları (uçlarına elle ok konmuş sıradan tel) **Araçlar > Çizimi Düzenle** ile tüm sayfalarda bir kerede besleme hattı olur.

**Tuşlar.** *Yardım > Klavye Kısayolları* (`Ctrl+F1`) hepsini tek kartta gösterir. En yararlıları:

| Tuş | Ne yapar |
|---|---|
| `Esc` | pencereyi kapatır, çizilen ya da sürüklenen şeyden vazgeçer, tablo sayfasından çizime döner |
| `Ctrl+Q` | bir sayfaya (12), cihaza (F15) ya da komuta git |
| `1` ... `7` | seç, tel, çizgi, dikdörtgen, daire, yazı, malzemeler |
| `Boşluk` | son araç ya da malzeme yeniden; `Backspace` çizginin son noktasını geri alır |
| `Enter`, `F2` | seçili parçanın penceresi |
| `Ctrl` + sürükle | parçaları kopyalar; sürüklerken `Shift` düz tutar |
| Oklar | bir ızgara adımı; `Shift` ile dört, `Ctrl` ile 0,5 mm |
| `Ctrl+Tab`, `Ctrl+W` | sonraki sekme, sekmeyi kapat; `Ctrl+Home` / `Ctrl+End` ilk / son sayfa |
| `F3` | sonraki bulunan yer; tablo sayfasında `Ctrl+F` süzgecine gider |

**Bağlantı numaraları.** *Araçlar > Bağlantı Numaraları* (`Ctrl+T`) klemenslerin ve tellerin tüm numaralarını bir harita olarak gösterir: mavi kullanılıyor, boş olan boş, turuncu birden çok yerde. Birine tıklayınca her yerde neyi bağladığını görürsünüz; boş bir numarayı seçili klemense verebilirsiniz. Yeni klemens kendini numaralar: adı olan bir hatta hattın adını, yoksa sıradaki boş numarayı alır. **Numarasız klemensleri numarala...** bunu tüm çizim için, sağ tık > **Bu klemensleri numarala...** seçilenler için yapar. Klemensin penceresi, numara başka bir yerde de varsa hemen söyler; başka sayfalarda da kullanılan bir tel numarası o sayfaları yanında gösterir.

### 1.2 Malzemelerin yanındaki etiketler

Program her etiketi malzemenin yanında, çizgi ve yazı olmayan bir yere koyar. Başka yere almak için etiketin kendisini sürükleyin; malzemeye sağ tıklama > **Etiketi malzemenin yanına geri koy** bunu geri alır.

### 1.3 Parametre tabloları

**Parametreler** düğmesi (ya da **Araçlar > Parametre Tablosu...**) invertör ve sürücü parametreleri için tablo yapar: ad, değer ve istenirse not. Yan yana kaç sütun duracağını seçin. `Ctrl+V` Excel'den bir listeyi ya da `P7 = 0.1` gibi satırları yapıştırır. Yerleştirmek için sayfaya tıklayın, değiştirmek için tabloya çift tıklayın. Önce cihazı seçerseniz etiketi başlığın önüne gelir.

### 1.4 Kütüphanedeki bir malzemeyi değiştirmek

**Nerede kullanılıyor?** (listenin üstündeki büyüteç) yalnız malzemenin seçilen yönde durduğu yerleri listeler: "Klemens, köprü sağ alt". Yerleştirilmiş bir malzemeye tıklayınca listede satırı işaretlenir.

**Düzenle...** (Malzemeler paneli ya da yerleştirilmiş birine sağ tık > **Kütüphanedeki çizimini değiştir...**) malzemeyi çizim araçlarıyla birlikte kendi sayfasında açar. Kırmızı halkalar bağlantı noktalarıdır: diğer parçalar gibi taşıyın, **Bağlantı noktası** ile yenisini ekleyin, adlarını, kablo renklerini ve tam yerlerini sağdaki tabloya yazın (yeni yerleştirilen malzeme bu renklerle başlar). **Doldurulacak yazı**, yerleştirilen her malzemenin kendisi için doldurduğu bir yazıya yer açar: görev, akım değeri, model. **Kaydet...** sonra onu içeren çizimler için neyin doğru olduğunu sorar:

- Noktaların yeri aynı: değişiklik malzemenin kullanıldığı her yerde görünür; hiçbir bağlantı kopmaz.
- Noktaların yeri değişti ya da silindi: **Kaydet, bu projeyi de güncelle** yerlerine yenisini koyar ve telleri yeni noktalara götürür; **Kaydet, çizimler olduğu gibi kalsın** yerleştirilmiş olanlarda öncekini korur. Diğer projeler siz güncelleyene kadar her zaman öncekini korur.
- **Başka bir malzeme olarak kaydet** şimdikine dokunmaz.

**Birçok yerine tek malzeme.** Kütüphane her parçayı bir kez tutar. Birkaç yönde gerekenlerin listede her yön için bir satırı vardır; diğerleri `R` ile döndürülür, `M` ile aynalanır. Numaraları farklı bir kontak (23-24, 11-14) aynı malzemedir; kendi **Klemens numaraları** Özellikler'dedir. Motorun yıldız ya da üçgen bağlantısı *Component values* altındadır. O zamandan beri yenisiyle değiştirilmiş malzemelerle yapılmış bir çizim bunu Malzemeler panelinde turuncu bir satırla söyler: tıklayın (ya da **Kütüphane > Bu Çizimin Malzemelerini Güncelle...**), eskiyle yeniyi yan yana görün ve yenileri koyun. Teller gelir; bir yer ancak her şey önceki gibi bağlı kalıyorsa değiştirilir; `Ctrl+Z` geri alır.

Caddy++'tan dönüştürülen bir çizim kendi malzemelerini de getirir. Kütüphanede karşılığı olanlar listelenmez; turuncu satır onları kütüphaneninkiyle değiştirir. Kalanlar, çizimde kullanılıyorsa, en altta **Yalnız bu çizimde** grubundadır.

**Listeden çıkar** (sağ tık) kimsenin kullanmadığı bir malzemeyi gizler; onu içeren çizimlerde kalır. Geri koymak için bir gruba sağ tık > **Listeden çıkarılanları da göster**.

## 2. Elle eksiksiz bir proje

1. **Dosya > Yeni Proje...**: adı, klasörü ve dilleri girin.
2. **Sayfa > Sayfa Ekle...**: başlığı ve türü (elektrik, pnömatik, diğer) girin. Her sayfa için tekrarlayın veya sayfaları ilerledikçe ekleyin.
3. **Malzeme yerleştirme**: malzemeyi Malzemeler'de bulun (arama kutusuna yazın), sonra sayfaya sürükleyin; veya çift tıklayıp her kopya için sayfaya tıklayın. `R` döndürür, `M` aynalar, `Esc` yerleştirmeyi bitirir. Cihaz etiketi (`-K1`, `-Q2` ...) kendiliğinden artar; Özellikler'den değiştirebilirsiniz.
4. **Tel çizme**: Tel aracını seçin ve pinden pine tıklayın. Her tıklama bir köşe oluşturur; bir pine tıklamak teli bitirir, çift tıklama veya `Enter` teli herhangi bir yerde (örneğin başka bir telin üzerinde) bitirir. Kırmızı halkalar hiçbir yere bağlı olmayan tel uçlarını gösterir.
5. **Parça numaraları**: bir malzeme seçin ve Özellikler'de parça numarasını seçin. Parçalar **Kütüphane > Malzeme Veritabanı...** içinde tutulur. Numarayı cihaz başına tek bir malzemeye verin.
6. **Yazılar**: Yazı aracı, tıklayın, yazın. Çevrilmesi gereken yazılar için bunun yerine Çeviriler'den bir anahtarı sayfaya sürükleyin (bölüm 5).
7. **Tel numaraları**: **Tel Numaraları** sayfası (`Ctrl+5`) numarası olmayan tüm potansiyelleri listeler ve numara önerir. İstediklerinizi işaretleyip **Numaraları ver**'e basın.
8. **Kontrol**: **Araçlar > Projeyi Kontrol Et** (`F8`) sorunları (açık tel uçları, üst üste duran ya da bir malzemenin içinden geçen teller: bunlar sayfada hemen kırmızı görünür, çift etiketler, eksik çeviriler ...) düzeltme düğmeleriyle birlikte listeler.
9. **Yazdırma ve PDF**: **Dosya > Yazdır...** (`Ctrl+P`) sayfaları yazdırılacakları gibi gösterir. Sağda sayfaları seçin (tümü, gösterilen ya da `1-5, 12`), sonra **PDF olarak kaydet...** veya **Yazdır**. PDF'i programın kendisi yazar, yazıcı gerekmez: gerçek sayfa boyutu, keskin çizgiler, aranabilir yazılar, yer imi olarak sayfalar ve tıklanabilen sayfa referansları. Yazdırmak için yazıcıyı, A3 veya A4'ü, kopya sayısını, siyah beyazı ve kağıda sığdırmayı ya da 1:1'i seçin. **Dosya > PDF olarak kaydet...** tüm sayfaları bir kerede yazar. Gösterilen opsiyon kombinasyonu yazdırılır. **Dosya > Malzeme Listesini Dışa Aktar (CSV)...** parça listesini yazar.
10. `Ctrl+S` ile **kaydedin**. Her kayıt ayrıca bir sürüm saklar (bölüm 9).

**Farklı Kaydet** (`F12` ya da Kaydet'in yanındaki düğme) projeyi ekrandaki hâliyle yeni bir adla, kendi klasörüne kaydeder. Yeni projede devam edersiniz; eskisi son kaydedildiği gibi kalır. Eskisinde kalmak için *Yalnız kopya çıkar* tikini koyun. Sürümler ve yedekler eski projede kalır. Çizimi Automation Suite'te bir makine kullanıyorsa penceredeki tik onu bundan sonra yeni projeye geçirir; tik yoksa makine eskisinde kalır.

**Klasörden açma.** Her proje klasöründe projenin adını ve AutomationCad'in simgesini taşıyan bir dosya vardır, örneğin `FA 2020.acproj`: çift tıklamak projeyi açar, AutomationCad açıksa onun içinde. Bulunduğu klasörü açar; klasör taşınsa, kopyalansa ya da adı değişse de çalışır. Eski projeler açıldıklarında ya da kaydedildiklerinde bu dosyayı alır. Bir bilgisayar bu dosyaları, AutomationCad orada bir kez çalıştırıldıktan sonra tanır. Açık iki projenin adı aynıysa yanlarında klasörleri yazar.

## 3. Çizim ve düzenleme

| İşlem | Nasıl |
|---|---|
| Seçme | parçaya tıklayın; birkaç parça için çevrelerine kutu çizin; `Ctrl+A` hepsini seçer |
| Taşıma | seçimi sürükleyin veya ok tuşlarını kullanın; bağlı teller birlikte gelir: birbirinden ayrı dururlar, bir baraya biten tel bara boyunca kayar |
| Telin bir parçasını taşıma | o parçayı sürükleyin; uçları pinlerinde kalır |
| Tel köşesini değiştirme | teli seçip mavi noktayı sürükleyin (`Ctrl` = serbest hareket) |
| Döndürme / aynalama | `R`, `Shift+R`, `M`, `Shift+M` |
| Kopyala / yapıştır | `Ctrl+C`, `Ctrl+X`, `Ctrl+V` |
| Silme | `Del` |
| Geri al / yinele | `Ctrl+Z`, `Ctrl+Y` |
| Tel veya çizgiden parça kesme | Kırp aracı (`T`): parça kırmızı gösterilir, tıklama onu siler |
| Yakınlaştırma | fare tekerleği; `F` sayfayı sığdırır; sağ veya orta düğme görünümü kaydırır |

- Bir telin üzerine bırakılan malzeme teli pinlerinde keser. Telin numarası varsa program parçaların numaralarını sorar.
- Uç uca çizilen teller tek tel olur. Yalnızca kesişen teller bağlı değildir; bağlantıyı bir nokta gösterir.
- **Kendi malzemeleriniz**: malzemeyi çizgilerle çizin, hepsini seçin ve **Düzen > Seçimden Malzeme Oluştur...** komutunu kullanın. Bağlantı noktalarını belirlemek için önizlemeye tıklayın. Listede olan birini değiştirmek için: **Düzenle...** (1.4).

## 4. Sayfalar

- **Sayfayı Kopyala / Sayfayı Yapıştır** (veya proje listesinde `Ctrl+C` / `Ctrl+V`) bir sonraki sayfa numarasıyla kopya oluşturur. Başka bir açık projeye de yapıştırabilirsiniz; sayfanın kullandığı opsiyonlar ve yazılar birlikte gelir.
- **Yukarı / Aşağı Taşı** ve **Sayfaları Yeniden Numarala** sırayı ve numaraları değiştirir.
- **Sayfayı Opsiyon İçin Çoğalt** (yalnızca projede opsiyon varsa) sayfanın aynı numaralı ve harfli bir varyantını oluşturur (005B).
- Aynı anda birkaç proje açık olabilir; etkin yapmak için proje satırına tıklayın.

Antette makina kodu, sayfa adı, çizen ve kontrol eden, proje, revizyon ve çizim numarası, sayfa ve tarih bulunur: **Dosya > Proje Özellikleri...**. Resmi, proje klasöründeki `logo.png`, yoksa kütüphane klasöründekidir.

## 5. Yazılar ve çeviriler

Çizimdeki bir yazının **anahtarı** olabilir. O zaman çizim, seçili çizim dilindeki metni gösterir (menü satırındaki dünya simgesi) ve her metni yalnızca bir kez çevirirsiniz.

- **Ortak** anahtarlar kütüphanede saklanır ve tüm projelerce kullanılır. **Bu proje** anahtarları yalnızca bir projeye aittir.
- Sayfaya yazı koyma: anahtarı Çeviriler'den sayfaya sürükleyin veya seçip **Sayfaya yerleştir**'e basın.
- Mevcut bir yazıyı anahtara çevirme: sayfadaki yazıya sağ tıklayın.
- Nerede kullanıldığını görmek için bir anahtar seçin; o sayfayı açmak için bir kullanıma tıklayın.
- Düğmelerin yanındaki liste anahtarların yalnız bir bölümünü gösterir: Eksik çeviriler, Bu projede kullanılmayan, Başka bir anahtarla aynı metin.
- Bir anahtara sağ tıklayın (ya da **Diğer**): her proje için ortak ya da yalnızca bu proje, silme, sütun olarak yeni bir dil, diğer projelerdeki kullanımları.
- Bir şey değişince **Kaydet** belirir; o zamana kadar hiçbir şey yazılmaz.

## 6. Opsiyonlar (makine varyantları)

Tek proje bir makinenin tüm varyantlarını içerir. Opsiyon, makinede olabilen veya olmayan bir şeydir (soğutma ünitesi, tek fazlı besleme).

1. Projenin altındaki **Opsiyonlar** satırına (veya Opsiyonlar sekmesine) tıklayın ve artı düğmesiyle bir opsiyon ekleyin.
2. Opsiyonu seçin ve kaleme (**Düzenle**) basın. Artık çizdiğiniz her şey bu opsiyona aittir ve Sil yalnızca ortak bir parçayı bu opsiyon için kapatır. Bitince kaleme yeniden basın.
3. Veya: sayfada parçaları seçin, sağ tıklayın ve bir opsiyona atayın.
4. Listedeki işaret neyin gösterilip yazdırılacağını belirler. Aynı gruptaki opsiyonlar birbirini dışlar.
5. Kontrol (`F8`) izin verilen her kombinasyona bakar. **Dosya > Gösterilen Kombinasyonu Proje Olarak Dışa Aktar...** bir varyantı opsiyonsuz düz proje olarak yazar.

## 7. Araçlar

- **Sorunlar** (`Ctrl+7`; `F8` ya da **Araçlar > Projeyi Kontrol Et** çizimin yanında açar): liste siz çalışırken açık kalır. Parçaya gitmek için satıra çift tıklayın. Her sorunun düzeltme düğmeleri vardır; **Tüm güvenli düzeltmeleri uygula** zararsız olanları uygular. Sayfadaki bir düzeltmeyi `Ctrl+Z` geri alır.
- **Tek tek** (`Shift+F8` ya da Sorunlar sayfasındaki düğme): her sorun kendi sayfasında tek başına net görünür, gerisi bulanık kalır; yanındaki kart neyin yanlış olduğunu söyler. `Enter` düzeltir ve sonrakini gösterir, `Sağ` / `Sol` hiçbir şeyi değiştirmeden ilerler ve geri gider, `Ctrl+Z` düzeltmeyi geri alır, `F8` listeyi gösterir, `Esc` bulunduğunuz yere döner. **Elle** ya da çizime bir tıklama parçayı orada seçili bırakır; `Shift+F8` aynı sorundan devam eder.
- **Tel Numaraları**: numaralar projeyi sürdürür veya sayfa.sayaç (3.1, 3.2) biçimini kullanır. Kısa teller "numara gerekmez" olarak işaretlenebilir.
- **Bul ve Değiştir** (`Ctrl+F`, Düzen menüsü): bir yazıyı, etiketi, açıklamayı, parça numarasını veya tel numarasını tüm sayfalarda (veya yalnızca bu sayfada) bulur. Bir satırı seçmek parçayı gösterir. **Değiştir** seçili satırları veya tümünü değiştirir; `Ctrl+Z` sayfa sayfa geri alır. Çevrilmiş bir yazı projenin çevirilerinde değiştirilir.
- **Cihazlar** (`Ctrl+3`; `Ctrl+D` çizimin yanında): her cihaz açıklaması, parça numarası, üreticisi ve yerleriyle (sayfa.sütun). Etiketi, açıklamayı veya parça numarasını doğrudan tabloda değiştirin: yeni etiket cihazın tüm parçalarına (bobin ve kontaklar) verilir. Bir parçasına gitmek için satıra sağ tıklayın.
- **Giriş / Çıkışlar** (soldaki sayfa): çizimin tüm PLC giriş ve çıkışları tek tabloda; adresi, sayfa.sütunu, cihazı, parça numarası, tel numarası ve her dilde görev metniyle. Sayfa yerine buraya yazın: yeni cihaz adı tüm parçalarına gider, metin veya tel numarası sayfaya yazılır, **boş bir klemense yazılan cihaz oraya çizilir** (yanındaki gibi: aynı malzeme, klemens ve besleme hatları). Cihaz hücresini boşaltmak onu sayfadan kaldırır. Satıra çift tıklamak sayfada gösterir; sayfada `Ctrl+Z` geri alır.
- **PLC ve HMI'dan gelen değişiklikler**: Automation Suite makineyi okuduysa aynı tablo PLC etiketlerini ve çizimin son karşılaştırılmasından beri değişenleri gösterir: yeni giriş, başka adrese taşınan etiket, silinen etiket, yeni cihaz adı veya metin. **Tüm değişiklikleri çiz** onları çizer (yalnız bazıları için satırları seçin); **Çizim doğru** çizimi olduğu gibi bırakır ve bir daha sormaz. Soldaki listede sayfanın adının yanındaki sayı bunları sayar. Satıra sağ tık: **Automation Suite'te göster**.
- **Sonraki revizyonu bekleyen sorunlar**: çizim üretimdeki makineyle aynı kalmalıysa Sorunlar sayfasında sorunu seçip **Sonraki revizyonu beklesin**'e basın. Projede saklanır ve proje başka bir revizyon numarası alınca yeniden gösterilir.
- **Cihazları Yeniden Numarala** (Araçlar menüsü veya Cihazlar sayfası): çizim sırasıyla yeni etiketler; ya her harf için bir sayaç (-K1, -K2 ...) ya da sayfa + sayaç (-K3.1, -K3.2 ...). Harfleri seçin; klemensler ve referans okları değişmez. Pencere her değişikliği yapılmadan önce gösterir.
- **Potansiyelin Tamamını Seç** (`Ctrl+Shift+P` veya tele sağ tık): ona bağlı tüm telleri seçer; numarasını, bağladığı cihaz uçlarını ve aynı potansiyelin devam ettiği diğer sayfaları (aynı tel numarası veya referans oku) söyler. Sağ tık menüsü o sayfalara götürür.
- **Çizimi Düzenle...** (Araçlar menüsü): bağsız kablo renkleri, görevler ve akım değerleri malzemesinin parçası olur; bir telin altında gizli kalan çizgiler ve iki kez çizilmiş şeyler silinir; tellerdeki bir milimetrelik basamaklar düzelir. Caddy++'tan veya PDF'ten dönüştürülmüş çizimlerde telleri de bütünleştirir. Orada her köşe ayrı küçük bir çizgi, tel numarası da yalnızca bir yazıdır; sonra tel, pinden pine köşeli tek bir çizgidir ve numarası ona aittir. Ne yapıldığını görür ve kalıp kalmayacağına karar verirsiniz. Sorunlar sayfası buna ihtiyacı olan sayfaları söyler. "SG = Kahve-Beyaz" gibi alt alta notlar tablo olur, değerler etiketin altına geçer, değiştirilen malzemeden kalan küçük çizgiler silinir. Tablodaki renk (BN-WH) ve çeviri listesindeki sözcükler çizimin dilinde görünür.
- **Devre makroları**: bitmiş bir devreyi seçin (örneğin bir motor yol verme veya bir valf çıkışı) ve **Düzen > Seçimi Makro Olarak Kaydet...**'i kullanın. **Düzen > Makro Ekle...** (`Ctrl+M`) tüm makroları resimleriyle gösterir ve seçileni fare konumuna koyar; her cihaz yeni bir etiket alır, bir cihazın parçaları (bobin ve kontak) tek etikette kalır. Makrolar kütüphanenin `macros` klasöründeki dosyalardır; böylece her projede kullanılabilirler. Programla iki örnek gelir.
- **Listeden PLC giriş / çıkışları** (Araçlar menüsü): G/Ç listesini Excel'den yapıştırın (adres, açıklama, etiket) veya bir CSV dosyası yükleyin. Program her 8 (veya 16) adres için bir sayfa çizer: referans oklu besleme hatları, sensör veya buton (girişler) ya da valf bobini, lamba veya kontaktör (çıkışlar), saha klemens grubundan bir klemens, adresiyle PLC ucu ve her sütunun altında fonksiyon yazısı. Mitsubishi adresleri sekizlik sayılır (X7, X10). Etiket harfi malzemeyi seçer (-B sensör, -S buton, -Y valf bobini, -H lamba); malzeme sütunu bunu geçersiz kılar. **Bütün PLC kartları** (kütüphanede varsa açıktır) bunun yerine FX5-16EX / FX5-16EYT kartlarını Kaban sayfalarındaki gibi çizer: sayfa başına 16 nokta, kart tek malzeme ve her klemensin görevi içinde.
- **Kablolar**: telleri seçin, sağ tıklayın, **Telleri Kabloya Koy...**: kablo etiketini (-W1) ve damarları girin (1 = soldan sağa 1, 2, 3 ... veya BN,BU,BK gibi bir liste). Her tel bir kablo işareti gösterir (-W1:BN). **Araçlar > Kablolar...** her kablonun tipini, parça numarasını, damar sayısını ve uzunluğunu tutar. **Liste Oluştur** her damarı ve bağladığı cihazları gösteren bir kablo listesi ekler; Sorunlar sayfası tanımsız kabloları, eksik damarları, iki kez kullanılan damarı ve kablonun sahip olduğundan fazla damarı bildirir.
- **AutoCAD için DXF**: **Dosya > Sayfayı DXF Olarak Dışa Aktar** veya **Tüm Sayfaları DXF Olarak Dışa Aktar** çizimi çerçeve ve antetle yazar. Malzemeler etiket ve açıklamaları öznitelik olan bloklara dönüşür; Türkçe harfler korunur.

## 8. Çapraz referanslar ve listeler

- **Çapraz referanslar**: aynı etiketi taşıyan malzemeler tek bir cihazın parçalarıdır (kontaktör bobini ve kontakları). Her birinin yanında mavi bir liste diğerlerinin yerini alt alta sayfa.sütun olarak gösterir (`10.3` = sayfa 010, sütun 3), Kaban çizimlerindeki gibi. En çok dört satır yazılır; `+12`, on iki yer daha var demektir. **Görünüm > Çapraz Referansları Göster** hepsini kapatır. Liste bir yeri kalabalıklaştırıyorsa: sağ tık > **Diğer Yerleri Yanına Yaz** (birkaçı için birden ya da projenin tüm klemensleri için de) veya malzemenin penceresindeki tik. Aynı menüdeki diğer parçalara gitme komutu çalışmaya devam eder.
- **Röleler ve kontaktörler**: cihaz, bobindir: parça numarası, açıklaması ve kontaklarının listesi orada durur. Kontaklar (tek kutup ya da **Kontaktör kontakları, 3 kutuplu**) yalnızca etiketini taşır ve tek yer gösterir: bobinin yerini. Bir kontağa çift tıklayıp bobinini listeden seçin. Ana kontaklarının yanına ikinci kez çizilmiş bobini (eski çizimler) **Araçlar > Çizimi Düzenle** kaldırır.
- **Mavi numaralar bağlantıdır**: tıklayınca o sayfaya gidilir, malzeme kısa süre halka içinde gösterilir. `+12` tüm yerlerin listesini açar. **Geri** (sol alttaki düğme, araç çubuğundaki ok, `Alt+Sol` ya da farenin geri düğmesi) tam geldiğiniz görünüme döner, `Alt+Sağ` yeniden ileri gider.
- **Kabloyu takip et** (`G` ya da sağ tuş menüsü): çizimin yanındaki pencere, seçili kablonun tüm sayfalarda gittiği her yeri gösterir: kablosu işaretli bir resim, sayfa ve ulaştığı bağlantılar. Klemenslerden, aynı tel numaralarından ve referans oklarından geçerek devam eder. Bir eleman seçiliyse her kablosunu gösterir - bir sensörde beslemesini ve PLC girişini. Çizimde başka bir kabloya tıklayın, pencere onu takip eder; bir yere tıklayın, sayfası açılır. `G` veya `Esc` kapatır.
- **Referans okları**: bir potansiyel başka sayfada devam ediyorsa teli *Sayfa referansı* malzemesinde bitirin (Malzemeler, Reference grubu) ve sonraki sayfada aynı malzemeyle, telin yönüne göre döndürüp ya da aynalayıp başlatın; etiket kendiliğinden telin üstünde durur. Özellikler'de ikisine aynı etiketi verin, örneğin `24V`. Her ok, eşinin sayfasını gösterir. Etiketsiz bir ok, telinin numarası yerine geçer; bir cihazın ve soketinin adını taşıyan ok (`E5 CN1A`) o cihaza götürür. Oka elle yazılmış sayfa.sütun yalnızca program başka uç bulamadığında kullanılır. Sorunlar sayfası hiçbir yere gitmeyen okları ve iki farklı cihazda olan etiketleri listeler.
- **Listeler**: **Araçlar > Liste Oluştur...** çizimlerden liste sayfaları yazar: içindekiler (sayfa 000), malzeme listesi, cihaz listesi, klemens listesi ve tel listesi. Bunlar normal sayfalardır: çizimler gibi gösterilir, yazdırılır ve kaydedilir. Çizimleri değiştirdikten sonra **Araçlar > Listeleri Güncelle**'ye (`F9`) basın. Liste sayfalarını elle düzenlemeyin; sonraki güncelleme onları değiştirir.
- **Malzemenin değerleri**: bir sürücünün modeli, ekseni ve döner anahtarı (SW1), bir invertörün görevi ya da PLC kartının klemens yazıları **Özellikler**'de *Component values* altındadır. (*Geometry* altındaki *Turned on the page*, malzemenin sayfada nasıl döndürüldüğüdür, anahtar değildir.) Çevrilmiş yazılar malzemeye çift tıklanarak değiştirilir.
- **Antetteki açıklama**: proje özelliklerindeki **Title Block Text** her sayfada aynıdır (Elektrik Devre Baglanti Semasi); sayfaların kendi adları o zaman yalnızca sayfa listesinde durur.
- **Malzeme içe aktarma**: **Kütüphane > Malzeme İçe Aktar (JSON / CSV)...** bir dosyadan parça ekler. Tabloda `partNo` ve isteğe bağlı `manufacturer`, `group`, `tr`, `en`, `specs`, `stockNo` başlıklı bir başlık satırı olmalıdır. Mevcut parçalar korunur; yalnızca boş alanları doldurulur.
- **Caddy++ projeleri**: dönüştürülen projeler eski çizimlerin malzemelerini kendi `symbols` klasöründe tutar; bunlar Malzemeler'de *Caddy* grubunda görünür. **Dosya > Proje Aç...** ile `project.json` dosyasını seçerek açın. Parça numaraları, **Kütüphane > Malzeme İçe Aktar** ile `Import/Caddy-components.json` alındıktan sonra malzeme listesinde bulunur. Bağlantı noktası olmayan çizilmiş bir kutuda biten teller Sorunlar sayfasında açık uç olarak görünür; Caddy++'ta da öyle çizilmişlerdi.

## 9. Sürümler

Her kayıt bir sürüm saklar. **Dosya > Sürüm Geçmişi...** bunları gösterir: iki sürümü veya bir sürümü güncel çizimle karşılaştırın (değişiklikler renkli), bir sürümü veya tek bir sayfayı geri yükleyin ya da bir sürümü ayrı proje olarak açın.

## 10. AI ile çalışma

Program bir AI ile kendiliğinden konuşmaz. AI'ın ihtiyaç duyduğu her şeyi içeren bir **prompt** (metin) yazar; siz bunu herhangi bir AI sohbetine (Claude, ChatGPT ...) yapıştırırsınız ve program AI'ın yanıtını geri okur. Siz göndermeden hiçbir şey hiçbir yere gitmez.

### 10.1 Hiç çizmeden eksiksiz bir proje

1. **AI > Yeni AI İsteği...** ve **Yeni proje oluştur**'u seçin.
2. Makineyi kendi sözlerinizle, istediğiniz dilde anlatın: besleme, motorlar, valfler, sensörler, PLC, her birinin ne yaptığı, kaç sayfa beklediğiniz. Ne kadar kesin olursa o kadar iyi.
3. **İlgili belgeler** ekleyin (G/Ç listesi, şartname, parça listesi; metin veya CSV dosyaları). Metin dosyaları prompta konur; diğer dosyalar (PDF, resim) için pencere, bunları sohbete kendiniz eklemenizi söyler.
4. **Örnek projeler** altına kendi bitmiş projelerinizden bir iki tane ekleyin. AI tarzınızı bunlardan alır: sayfa düzeni, etiket adları, tel numaraları, yazılar.
5. **Prompt oluştur**'a, sonra **Panoya kopyala**'ya basın. AI sohbetine yapıştırıp gönderin.
6. AI'ın yanıtının tamamını kopyalayın. **AI > AI Cevabını İçe Aktar...**, yeni boş bir klasör seçin, **Yapıştır**, **Kontrol et**, sonra **Dosyaları yaz**.
7. Proje açılır. `F8`'e (kontrol) basın ve sayfalara göz atın. Küçük şeyleri elle düzeltmek daha hızlıdır; büyük şeyler için yeni bir istek hazırlayın (10.2).

### 10.2 Bir projeyi AI ile değiştirme

1. Projeyi açın. **AI > Yeni AI İsteği...** ve **Açık projeyi değiştir / genişlet**'i seçin.
2. Değişikliği anlatın ("002 sayfasına kontaktörlü ve termikli ikinci bir konveyör motoru ekle", "tüm yazıları Almancaya çevir", "ISITMA opsiyonunu ekle ...").
3. Promptu oluşturun, sohbete yapıştırın, yanıtı aynı proje klasörüne alın.
4. Program, içe aktarmadan önce ve sonra birer sürüm saklar ve bunları karşılaştırmayı önerir; böylece AI'ın tam olarak neyi değiştirdiğini görürsünüz. Mevcut dosyalar ayrıca bir `_backup` klasörüne kopyalanır.

### 10.3 İyi sonuç için

- Nelerin değişmemesi gerektiğini söyleyin ("001 sayfasına dokunma").
- AI'dan varsayımlarını listelemesini isteyin; prompt bunu zaten ister. Okuyun.
- Yanıt yarıda kesilirse sohbete "devam et" yazın ve tüm parçaları birlikte içe aktarma penceresine yapıştırın.
- İçe aktarma hata bildirirse hata satırlarını sohbete kopyalayın ve AI'dan o dosyaları düzeltmesini isteyin.
- Büyük projeler: "Açık proje, sayfaları" yanına değişikliğin ilgili olduğu sayfaları yazın (`1-5, 12`); AI bunları tam, diğerlerini cihazlarının listesi olarak alır.
- **Makinenin giriş / çıkışları**: Automation Suite çizimin makinesini tanıyorsa işaretlidir; AI PLC etiketlerini ve HMI metinlerini alır, hangilerinin çizilmediğini görür.
- Çizim açıkken dosyalarını başka bir program (suite, AI) yazarsa, pencereye döndüğünüzde program çizimi yeniden okur.

### 10.4 Programın nasıl kullanılacağını AI'a sorma

**Yardım > Nasıl yapılacağını AI'a sor...** bu kılavuzu ve açık projenizin kısa bir özetini içeren bir prompt hazırlar. Ne yapmak istediğinizi yazın (veya boş bırakın), promptu kopyalayıp bir AI sohbetine yapıştırın. AI bundan sonra AutomationCad rehberi olarak yanıt verir: menüleri ve düğmeleri adım adım, sizin dilinizde söyler; aynı sohbette sormaya devam edebilirsiniz.

## 11. Tuşlar

| Tuş | İşlem |
|---|---|
| `Ctrl+N`, `Ctrl+O`, `Ctrl+S`, `Ctrl+Shift+S`, `F12` | yeni, aç, kaydet, tümünü kaydet, farklı kaydet |
| `Ctrl+P` | yazdır |
| `Ctrl+R`, `Ctrl+I` | AI isteği, AI cevabını içe aktar |
| `Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Del` | seçili parçaları kopyala, kes, yapıştır, sil; proje listesinde sayfaları kopyalar, yapıştırır ve siler |
| `Ctrl+Z`, `Ctrl+Y` (veya `Ctrl+Shift+Z`), `Ctrl+A` | geri al, yinele, tümünü seç |
| `F2` | proje listesinde seçili sayfanın veya projenin özellikleri |
| `F1` | bu kılavuz |
| `Ctrl+1` ... `Ctrl+7` | soldaki listenin sayfaları, Ana Sayfa'dan Sorunlar'a; `Alt+Home` da Ana Sayfa'dır |
| `Ctrl+B` | soldaki liste: adlarla ya da yalnız simgeler |
| `F11` | tam ekran ve geri |
| `PageUp`, `PageDown` | önceki / sonraki sayfa |
| `F5` | projeyi diskten yeniden yükle |
| `F8` | projeyi kontrol et: sorunlar çizimin yanında |
| `Shift+F8` | sorunlar sayfalarında tek tek |
| `F9` | oluşturulan listeleri güncelle |
| `Ctrl+F` | bul ve değiştir |
| `Ctrl+D` | cihazlar çizimin yanında |
| `Ctrl+M` | devre makrosu ekle |
| `Alt+Sol`, `Alt+Sağ` | gelinen yere geri, yeniden ileri |
| `Ctrl+Shift+P` | seçili telin potansiyelinin tamamını seç |
| `R`, `Shift+R`, `M`, `Shift+M` | döndür, aynala, ters çevir |
| `G` | kabloyu takip et: gittiği her yer |
| `T` | kırp |
| `F` | tüm sayfa |
| `W` | sayfa pencere genişliğinde |
| `Z` | tüm sayfa / son çalışılan yakınlık, farenin yerinde |
| `Enter` | seçili malzemenin penceresi |
| `Esc` | seçili aracı bitirir; `Enter` teli veya çizgiyi bitirir |
| ok tuşları | seçimi bir ızgara adımı taşır |

## 12. Dosyalar

Proje bir klasördür: `project.json`, `translations.json`, `pages/001.json` ... Kütüphane (malzemeler, veritabanları, ortak çeviriler) tüm projelerin paylaştığı ayrı bir klasördür: programın klasöründeki `Library` (**Kütüphane > Kütüphane Klasörünü Aç**). Programın ayarları `_data` klasöründedir; çizimleriniz seçtiğiniz yerde durur - Proje Aç ve Yeni Proje pencereleri projeler klasöründe açılır (`C:\Kaban Files\Şemalar`, dişli > **Projeler Klasörü...**). **Yardım > Dosya Biçimi Açıklaması** her alanı açıklar; AI'a verilen metin de budur. Dosyaları bir metin düzenleyicide düzenleyebilirsiniz; `F5` yeniden yükler.
