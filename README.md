# CreateMyRoute: İstanbul Toplu Taşıma Rota Planlayıcı

İstanbul'da iki nokta arasında toplu taşıma rotası bulan web uygulaması. Rota hesaplamak için hazır bir servis kullanılmıyor; graf, BFS, Dijkstra, Trie, sıralama ve arama algoritmaları projede elle yazıldı. Hatlar, duraklar ve süreler resmî kaynaklardan (İETT, Metro İstanbul, İBB Açık Veri) alınıyor; kapalı hatlar ve trafik yoğunluğu her aramada canlı okunup rotalara yansıtılıyor. Araçların anlık konumu, gecikmesi ve iptal edilen seferler bilinmiyor; süreler tarife ve sefer sıklığından hesaplandığı için yaklaşıktır. Tahmini (resmî olmayan) her süre ekranda "tahmini" notuyla gösteriliyor.

- **Teknoloji:** ASP.NET Core Razor Pages, .NET 10, C#
- **Veri:** 12.530 durak, 114.192 bağlantı (metro, Marmaray, metrobüs, tramvay, vapur, otobüs, minibüs, dolmuş, füniküler, teleferik, yürüme), 4.772 gezi yeri, 34 semt

## Nasıl çalıştırılır?

1. `CreateMyRoute.slnx` dosyasını Visual Studio ile aç.
2. **F5**'e bas. Tarayıcıda ana sayfa açılır.
3. İlk aramada graf kurulur; konsolda `Graf yüklendi: 12530 durak, 114192 bağlantı` yazısı görünür.

**Anahtarlar:** Koda yazılmaz; **User Secrets**'ta durur (projeye sağ tık → *Manage User Secrets*).

| Anahtar | Ne için | Yoksa |
|---|---|---|
| `OpenRouteService:ApiKey` | Yürüme ve minibüs / dolmuş süreleri ([openrouteservice.org](https://openrouteservice.org), ücretsiz üyelik) | Daha önce alınıp diskte saklanan süreler kullanılır; hiç yoksa yürüme ve minibüs / dolmuş bağlantıları eklenmez |
| `Gemini:ApiKey1` | Listede ve adres aramasında olmayan bir yerin konumunu yapay zekâya sormak | Uygulama yapay zekâ olmadan çalışır |

**İlk açılış:** Veriler indirilir ve OpenRouteService'e durak çiftlerinin süreleri sorulur; birkaç dakika sürebilir. Sonuçlar `App_Data` klasöründe saklanır (git'e gönderilmez); sonraki açılışlarda sadece yeni ya da eskimiş (30 günden eski) çiftler sorulur. OpenRouteService'in günlük sınırı 500 sorgu, her sorgu en fazla 3500 durak çifti.

**Canlı veri:** İnternet bağlantısı gerekir. Bir kaynağa ulaşılamazsa diskteki son indirilen veri kullanılır, o da yoksa uygulama o veri olmadan çalışmaya devam eder.

## Özellikler

- **Rota kartları:** Aynı yolculuk için 8 farklı stratejiyle (Dijkstra, aktarma cezalı Dijkstra, BFS, 0-1 BFS, sadece raylı, yürümesiz, vapurlu) rotalar paralel bulunur, her ölçütün en iyisi ayrı kartta gösterilir.
- **7 sıralama ölçütü:** En kısa süre, en az aktarma, en az durak, en az ulaşım aracı türü, en az yürüme, trafiksiz (en çok raylı sistem), manzaralı (en çok vapur).
- **Alternatif rotalar:** Gösterilen rotaların hatları cezalandırılıp Dijkstra tekrar çalıştırılır; farklı hatlardan giden 2 rota daha önerilir.
- **Adresten / koordinattan rota:** Arama kutusuna durak, semt ya da gezi yeri yerine adres ("Bağdat Caddesi 300, Kadıköy"), koordinat ("41.02570, 29.01352"; Haritalar'dan kopyalanır) yazılabilir ya da "📍 Konumum" düğmesiyle tarayıcının bulduğu konum alınır. Adres OpenStreetMap Nominatim ile noktaya çevrilir (yalnızca cadde / sokak, bina, kapı numarası, mekân, durak düzeyinde; yalnızca ilçe ya da mahalle bulunursa kabul edilmez, yerin konumu yapay zekâya sorulur ve nokta gibi işlenir). Noktadan kuş uçuşu 1 km içindeki en yakın 40 durağa yaya yolu süresi OpenRouteService'e tek sorguda sorulur (noktanın konumu başına 1 sorgu, sonra `App_Data/konum-yurume.json` önbelleğinden); evden ilk durağa ve son duraktan gidilecek yere yürüme rotanın ilk / son adımı olur. Evden durağa en fazla 15 dk (bizim sınırımız; duraklar arası 10 dk'dan uzun, çünkü evin yakınında durak olmayabilir). Durak adıyla aramada süre duraktan durağadır.
- **Gerçek yürüme yolları:** Duraklar arası yürüme, OpenStreetMap yaya yollarındaki mesafedir (OpenRouteService), kuş uçuşu değil; süre bu mesafe ÷ 4 km/sa (kullanıcının kararı: her yerde 4 km/sa, daha hızlı yürüme yok). En fazla 10 dk; art arda iki yürüme yok (yürü → bin → yürü olur).
- **Kapalı yollar (canlı):** Metro İstanbul'un sefer durumlarındaki kapalı hat ve istasyonlar ile Şehir Hatları'nın bugünkü duyurularındaki iptal edilen vapur hatları rotalarda kullanılmaz (saatli iptalde hat, duyuruda listelenen ilk ve son sefer saati arasında kapalıdır). Kapalı istasyonda araç durmadan geçer. İETT'nin bugünkü duyuruları her aramada okunur: çalışmayan otobüs / metrobüs hatları, kapalı hat parçaları ("Zincirlikuyu – Söğütlüçeşme arasında hizmet veremeyecek") ve uğranmayan duraklar, duyurudaki saatler içinde rotalarda kullanılmaz. Duyuru bir yön belirtiyorsa ("Bakırköy yönünde", "Haramidere istikametinde") kapanış sadece hattın o yönüne uygulanır, ters yön çalışmaya devam eder; "gidiş / dönüş yönünde" gibi bir durağa karşılık gelmeyen yönlerde iki yön birden kapanır. Bitiş tarihi verilmeyen geçici değişiklikler, İETT "eski güzergâhına dönmüştür" diye duyurana kadar geçerli sayılır.
- **Bugünün tarifesi:** Hafta içi, cumartesi ve pazar tarifeleri ayrıdır; bugün seferi olmayan otobüs / metrobüs bağlantıları ve vapur hatları rotalarda kullanılmaz. İETT bayramlarda tarih tarih hangi tarifenin uygulanacağını duyurur ("20 Mart Cuma | Cumartesi Tarifesi"); bu duyurular okunur, duyuru yoksa haftanın günü geçerlidir. Vapurda Şehir Hatları'nın tarifesi "Pazar ve resmî tatil günleri" dediği için tam gün resmî tatil pazar tarifesi sayılır (tatil günleri Diyanet'in resmî tatil listesinden). Arefe (yarım gün) normal gün sayılır. Özel tarife uygulanan gün sonuç sayfasında belirtilir.
- **Canlı yoğunluk puanı:** İBB'nin 5 dakikada bir güncellenen trafik indeksi gösterilir (🟢 akıcı, 🟡 normal, 🟠 yoğun, 🔴 çok yoğun) ve karayolu sürelerine yansıtılır (ayrıntı: *Süreler nereden geliyor?*).
- **Yazarken öneri:** "ka" yazınca Kadıköy, Kabataş, Karaköy... önerilir.
- **Esnek arama:** Durak, gezi yeri ("Ayasofya") ya da semt adı ("Talatpaşa") yazılabilir; büyük/küçük harf ve Türkçe karakter farkı önemsizdir. Listede ve adres aramasında olmayan yerin konumunu yapay zekâ verir; yakın duraklar ve oraya yürüme süresi koordinat yazılmış gibi hesaplanır (konum yaklaşıktır, kullanıcıya not düşülür).
- **Durakta bekleme:** Araca her binişte (yola çıkarken, aktarmada, yürüdükten sonra, aynı hatta ters yöne dönerken) durağa varış saatinden sonra o durağa gelen ilk aracın saatine kadar beklenir. Saati bilinen bir araca aktarmada gelen araç en az 3 dk sonra olmalı (tahmini aktarma payı). Aktarmada ekranda "X dk yürüme + Y dk bekleme = Z dk aktarma" yazar. Dijkstra en hızlı rotayı bu beklemelerle seçer; o saatten sonra seferi kalmayan hat kullanılmaz (ayrıntı: *Süreler nereden geliyor?*).
- **Yola çıkış saati:** Normalde arama anıdır. Adrese `?At=2026-12-14T10:00` eklenirse o saate göre hesaplanır; canlı trafik yerine o gün türünün (hafta içi / cumartesi / pazar) o saatteki olağan trafiği uygulanır: İBB'nin son 28 günlük saatlik indeksinin o saatteki ortalaması (ekranda en sakin ve en yoğun günle birlikte yazılı).
- **Saate göre trafik:** Yola çıkılan saatte canlı (ya da seçilen saatin olağan) trafik, yolculuk sonraki saatlere taşarsa o saatlerdeki otobüs / minibüs / dolmuş adımlarında o gün türü ve saatin olağan trafiği uygulanır (İBB, son 28 gün; ör. 17:30'da çıkılan yolculuğun 18:00'den sonraki otobüsü 18:00 trafiğiyle). Arama da (Dijkstra) aynı kuralla seçer. Canlı ölçüm yalnızca ölçüldüğü saat için bilindiği için geçişte ayrıca bir süre seçilmedi: saat değişince değişir. A* tahmini, trafiğin en hafif saatine göre kurulur ki tahmin gerçek süreyi aşmasın.
- **En geç çıkış saati:** İlk aracın saati biliniyorsa (tarife ya da sefer sıklığı) her rotada "Yola en geç şu saatte çık: 08:35" ve ilk durakta bekleme hariç yolculuk süresi yazar (Google Haritalar'ın gösterdiği süreyle aynı ölçü). Toplam süre ve sıralama değişmez: yola çıkış saatinden varışa kadar, ilk bekleme dahil. İlk binişte bekleme tahminiyse (minibüs 10 dk, Marmaray 8–15 dk) yazılmaz.
- **Süre aralığı:** Her rotada ortadaki tahminin yanında verideki en iyi ve en kötü durum yazar ("~44 dk (en iyi–en kötü: 42–45 dk)"). Parçaların veriden bilinen oynama payları toplanır: seçilen saatte karayolu adımlarında İBB'nin son 28 günde o gün türü ve saatte ölçtüğü en sakin / en yoğun trafik (adımın başladığı saate göre); raylı hatlarda trenin tam geçiş saati bilinmediği için 0 ile sefer aralığı arası bekleme (aktarma payı korunur; ilk trene kadar beklemek gibi aralıktan uzun bekleme sabit); Marmaray'da 8–15 dk bekleme. Otobüs / vapur tarifesi, yürüme ve minibüs / dolmuşun tahmini 10 dk beklemesi için veride aralık yok, sabit girer. Canlı trafikle (şimdi) aramada yola çıkılan saatte trafik payı yoktur (anlık ölçüm kullanılır), sonraki saatlerdeki adımlarda vardır. İETT seferlerinin saatler arası farkı ayrıca eklenmez: o fark da trafikten geldiği için iki kez sayılırdı.
- **Gece kuralı:** Minibüs ve dolmuşun çalışma saatleri yayımlanmıyor; 23:00–06:00 arası bunlara binen rota önerilmez (kullanıcının kararı; 23:00'ten önce binilmişse yolculuk sürer).
- **Gezi planı:** Güzergâha yakın müze, park vb. önerilir; seçilen yerlere en kısa sırayla uğranır. Yerler arası her parça ana sayfada seçilen ölçüte göre kurulur (vapurlu seçildiyse vapurlu, az aktarmalı seçildiyse az aktarmalı; o ölçütte rota yoksa en hızlı); gezilecek sıra yine en kısa toplam süreye göre seçilir. 4.772 yer var: ilk 98'i elle seçildi; 465'i OpenStreetMap'ten alındı (12 Aralık 2026, Overpass API); 2.500'ü market ve 1.060'ı yeme-içme zincirlerinin şubesi, 646'sı zincir olmayan lokanta (aşağıda); Galata'daki Acıbadem Kurabiyecisi OpenStreetMap'te olmadığı için kullanıcının bilgisiyle Galata Kulesi'nin durağına (Kemeraltı) bağlandı. OpenStreetMap'ten: Wikidata kaydı olan müze, tarihi yer, park ve alışveriş merkezleri (küçük çeşme, türbe, mescit gibi yerler alınmadı); Wikidata kaydı olmasa da millet bahçeleri, tabiat parkları, kent ormanları, korular, botanik bahçeleri ve mesire alanları (piknik alanları, hatıra ormanları ve mahalle parkları alınmadı); restoran, tatlıcı, fast food ve kafelerde OpenStreetMap'te Wikidata kaydı olan yer çok az olduğu için tanınmış yerler elle seçildi, adları ve konumları OpenStreetMap'ten. Wikidata kaydı olmayan tanınmış alışveriş merkezleri (Mall of İstanbul, Akbatı, Marmara Forum, Maltepe Piazza, Viaport Asia Outlet, Meydan İstanbul, Optimum vb.) OpenStreetMap'teki alışveriş merkezleri arasından elle seçildi. Zincirler (Faruk Güllüoğlu, Hafız Mustafa 1864, Saray Muhallebicisi, Mado, Koska, Ali Muhiddin Hacı Bekir, Bolulu Hasan Usta, Özsüt, Emirgan Sütiş, Pelit, Divan, Köfteci Yusuf, Köfteci Ramiz, HD İskender, Kahve Dünyası, Espressolab, Simit Sarayı, Tavuk Dünyası, Komagene, Bereket Döner, Kasap Döner, Baydöner, Etiler Marmaris, Oses Çiğ Köfte, Çiğköftem, Burger Yiyelim, Saloon Burger, Carl's Jr.): bütün şubeler değil, bilinen semtlerdeki (Sultanahmet, Eminönü, Karaköy, Taksim–İstiklal, Kadıköy, Beşiktaş, Üsküdar, Nişantaşı, Bebek, Ortaköy, Bağdat Caddesi, Bakırköy) birer şubesi alınmıştı (86 şube); 13 Aralık 2026'da kullanıcının isteğiyle bütün zincirlerin OpenStreetMap'teki bütün şubeleri eklendi ve Beltur, Caffè Nero, Gloria Jean's, Coffy, Nevada Coffee, Caribou Coffee, Tchibo, Kronotrop kafe zincirleri de girdi; restoran ve fast food'a lokanta, kebap, pide, börek ve döner zincirleri (Hacıoğlu, Kayseri Mutfağı, Balkan Lokantası, Mevlana Pide, Hacı Sayid, Pidem, Hacıbaşar Kebap, Kebapçı Çetin Usta, Uzunlar Kebap, Maydonoz Döner, Sarıyer Börekçisi, Taner Börek, Bülent Börekçilik, Meşhur Unkapanı Pilavcısı, Paşa Döner, İntiba Döner, Dönerci Celal Usta, Reis Döner, Usta Dönerci, Enbey, Baba Döner, İsos, Hot Döner, Hey Döner, Dönerci Ali Usta) eklendi; tatlıcılara pastane, muhallebici, baklavacı ve dondurmacı zincirleri (Fakı Mehmet Efendi, Tatbak, Tatlıbak, Beylerbeyi Profiterol, Alaçatı Muhallebicisi, Dilek, Cremeria Milano, Manolya, Diyar Burma, Gaziantep Baklavacısı, Karkayalar, Görgülü, Orhan, Cold Stone, Pinkberry, Murat Muhallebicisi, Şekerci Cafer Erol, Sinem, Maraş Dondurma) eklendi; alkol servis eden ya da emin olunamayan restoran zincirleri (BigChefs, Midpoint, Happy Moon's, Cookshop, Köşebaşı, Big Mamma's, SushiCo, Günaydın, balık restoranları) alınmadı. Zincir olmayan restoranlardan yalnızca adı geleneksel olarak alkolsüz bir türü söyleyenler alındı (pideci, köfteci, lahmacun, tantuni, mantı, çorba, ev yemekleri, esnaf / halk lokantası, İskender, cağ kebap, Konya mutfağı ve etli ekmek; 630 restoran, çiğ köfteciler fast food'a 16); adı yalnızca "kebap" ya da "lokanta" olanlar (bir kısmı alkol servis ediyor), ocakbaşı, meyhane, balık, bar, grill, pizza ve OpenStreetMap'te alkol servis ettiği yazanlar alınmadı; özel adı olmayan ("Kofte restaurant") ve bozuk adlı kayıtlar da alınmadı. Aynı adla birden çok yerde olan (36 ad) zincir sayıldı (1.060 yeni şube; aynı durağa bağlı ikinci şube alınmadı; adı başka bir dükkânın olup markası yanlış girilmiş kayıt alınmadı); `yerler.csv`'nin 5. sütunu (`Zincir`) zincirin adıdır ve öneride her zincirin yalnızca yola en az süre ekleyen şubesi gösterilir. Alkol satan ya da servis eden işletmeler (meyhane, bar, balıkçı, ocakbaşı, şık restoranlar ve alkolsüz olduğundan emin olunamayanlar) eklenmez (kullanıcının kararı). Her yer kuş uçuşu en yakın durağa bağlanır (en fazla 700 m; minibüs durağı yerine 200 m içindeki başka durak tercih edilir). Gezi süreleri resmî bir kaynaktan değil, elle yazılmış (`yerler.csv`, `ZiyaretDk`; yeni yerlerde kategoriye göre: müze 60, restoran 60, park 45, alışveriş merkezi 60, tarihi yer / tatlıcı / kafe 30, fast food 20 dk; tabiat parkı ve kent ormanı 120, millet bahçesi 60, koru / botanik / mesire 45 dk); ekranda "tahmini" notuyla gösterilir. **İlçe:** yerin adının yanında ilçesi parantez içinde yazar ("Ayasofya (Fatih)", "Mado (Bebek, Beşiktaş)"); ilçe, yerin OpenStreetMap konumunun (bulunamazsa bağlı olduğu durağın) OpenStreetMap ilçe sınırlarına göre hangi ilçede kaldığından bulundu (`yerler.csv` 6. sütun `Ilce`); kıyıdaki yerlere en yakın ilçe verildi, durağı grafta olmayan Zorlu Center'ınki elle yazıldı. **Akvaryumlar:** İstanbul Akvaryum (Florya) ve Turkuazoo (Forum İstanbul içinde, Forum'un durağı Kocatepe'ye bağlı) "Parklar ve Doğa" kategorisinde, gezi süresi 90 dk (elle; konumlar OpenStreetMap, 13 Aralık 2026). **Marketler:** A101, BİM, Şok, Hakmar (Hakmar Express dahil), Tarım Kredi Kooperatif Market, Çağrı ve CarrefourSA'nın (Carrefour Express dahil) İstanbul'daki bütün şubeleri OpenStreetMap'ten alındı (13 Aralık 2026, Overpass API, `shop=supermarket/convenience`, ad ya da marka eşleşmesi; 2.500 şube; 700 m içinde durağı olmayan 6 şube alınmadı). Kullanıcının kararıyla eklendi (alkol kuralının istisnası: bu zincirlerin bazı şubeleri alkol satabilir). Şube adı "Zincir (en yakın durak)", aynı durakta ikinci şube "… 2)"; her şube bir zincir sayılır, öneride her zincirin yalnızca yola en az süre ekleyen şubesi çıkar. Uğrama süresi 15 dk (elle). OpenStreetMap'te saati olan 1.163 şubenin açılış saati de eklendi. **Açılış saati:** yol üstündeki bütün yerler yine gösterilir, ekranda "açılış saatlerini gitmeden kontrol ediniz" notu yazar. 96 yerin açılış saati OpenStreetMap'ten alındı (`Data/acilis-saatleri.tsv`); varılacak saatte kapalı görünen yerin yanında "kapalı görünüyor, kontrol ediniz" uyarısı çıkar, okunamayan biçimde saat olduğu gibi gösterilir. Saati bilinmeyen yerlerde uyarı yoktur.
- **Haritada göster:** Her rota kartında ve gezi rotasında rota haritada çizilir (Leaflet 1.9.4, `wwwroot/lib/leaflet`; harita OpenStreetMap). Her araç türü ayrı renk, yürüme kesikli çizgi; başlangıç, varış, aktarma durakları ve gezilecek yerlerin durakları işaretlidir. Çizgiler duraktan durağa düz çizilir: hatların gerçek yol şekli (GTFS `shapes`) elimizdeki veride yok; otobüste duraklar sık olduğu için yolu yaklaşık izler, vapur, dolmuş ve ara durağı olmayan hızlı otobüs parçaları düz çizgidir. Durak konumları açılışta kurulan graftan (`StopLocations`), adresle aramada noktanın kendi konumu. **Öneri haritası:** kategori seçilince "Yol üstünde gezilecek yerler" kutusunda, yer seçmeden önce tek bir harita çıkar: hiçbir yere uğramadan giden en hızlı rota ve önerilen bütün yerler (yerin bağlı olduğu durakta, kategoriye göre renkli; aynı durakta birden çok kategori varsa nokta dilimli; üstüne gelince oradaki yerlerin adı ve yola ekledikleri süre). Başlangıç ve varış işaretleri önerilerin üstünde çizilir. Veriyi `Services/RouteMap.cs` hazırlar, `wwwroot/js/route-map.js` çizer.
- **Hava durumu:** Sonuç sayfasında yola çıkış saatinde başlangıç noktasının hava durumu (sıcaklık, durum, yağış olasılığı, rüzgâr) yazar; yağış, kar ve sert rüzgârda (hamle 50 km/sa üstü, eşik resmî değil) kısa uyarı çıkar. Kaynak Open-Meteo (CC BY 4.0, anahtarsız, 30 dk önbellek); Meteoroloji Genel Müdürlüğü'nün servisi dışarıdan istekleri reddettiği için kullanılamadı (`Services/WeatherService.cs`).
- **Rota bulunamayınca sebebi:** Rota yeniden denenir: kapanmalar uygulanmadan (sebep kapalı yollar), bugün sabah 08:00'de (sebep saat: seferler bitmiş / başlamamış; sabah için bağlantı verilir), bugünün tarifesi uygulanmadan (sebep gün: ör. pazar çalışmayan otobüs hattı; yarın sabah için bağlantı). Hiçbiri bulamazsa iki durak verideki hatlarla bağlanmıyor yazar.
- **Ücret:** Her rota kartında ve gezi rotasında toplu taşımayla kaç TL tutacağı yazar (İstanbulkart tam bilet). Tarife İBB'nin İstanbulkart, minibüs ve taksi dolmuş ücret tarifelerinden; rakamlar koda yazılmaz, PDF'ten okunur (bkz. **Tarife güncelleme**). Aşağıdaki rakamlar 20.07.2026 tarifesinden. Otobüs / metro / tramvay / füniküler / teleferikte ilk biniş 46,20 TL, ilk binişten sonraki 120 dk içinde aktarma basamakları (34,40 / 26,42 / 17,18); metrobüs, Marmaray ve M11 durak sayısına göre (aktarma indirimi yok, M11'de tarifenin yazdığı indirim nasıl uygulandığı bilinmediğinden tam); vapurda iskele çiftinin ücreti, aktarmayla binişte deniz aktarma ücreti, Adalar 151,23; ekspres / köprü geçişli otobüs hatlarında hattın ücreti (tarife değişme noktası olan hatta aralık); minibüs km'ye göre (duraklar arası kuş uçuşu toplamı), dolmuş hattın ücreti. Tarifede olmayan vapur iskele çiftleri (tarife eksik bir matrise atıf yapıyor) "bilinmeyen" yazılır. Hesaba katılmayanlar: gece 00:30–05:30 çift tarife, kişiselleştirilmiş kartla denize aktarmada %50 indirim, bazı hatlar arası ücretsiz aktarmalar, indirimli kartlar.
- **Arabayla:** Rotaların altında arabayla süre, km ve haritada yol çizgisi (gerçek yolu izler) gösterilir. Yol ve trafiksiz süre OpenRouteService yol tarifinden (`driving-car`, OpenStreetMap yolları); süre İBB trafik indeksiyle uzatılır (minibüsteki gibi `1 + indeks/100`, seçilen saatte o saatin olağan indeksi). Park yeri arama, köprü / otoyol ücreti ve trafiğin yolculuk boyunca değişmesi dahil değil. Her yeni başlangıç–varış çifti 1 ORS sorgusu (yol tarifi kotası günde 2000, matrix kotasından ayrı); cevap `App_Data/araba-rota.json`'da saklanır, 30 gün yeniden sorulmaz (`Services/CarRouteService.cs`).
- **Taksiyle:** Arabayla kartında aynı yol ve süreyle taksi ücreti yazar (sarı, turkuaz, 8 kişilik sarı, siyah taksi). Tarife İBB'nin "Taksi Taşımacılığı Segmentleri ve Ücret Tarifesi"nden (17.07.2026 tarih ve 813 sayılı İBB Meclis Kararı, 20.07.2026 tarifesinde sarı taksi açılış 71,94 TL, her 100 m 4,80 TL, yavaşken her dakika 9,98 TL, en az 230 TL); rakamlar PDF'ten okunur (bkz. **Tarife güncelleme**). Taksimetre gibi birimle hesaplanır (tamamlanan her 100 m ve her dakika). Taksimetre 12,5 km/sa'in altında dakikaya göre işlediği ve trafikte ne kadar yavaş gidileceği bilinmediği için ücret aralıktır: alt ucu açılış + 100 m birimleri, üst ucu buna trafiğin eklediği tam dakikalar × dakika ücreti eklenmiş hâli (tahmini, ekranda belirtilir). Gezi rotasında "taksiyle gezersen" satırı her yer arası ayrı taksi sayar (başlangıç → 1. yer → … → varış; yer, bağlı olduğu durağın konumu): her binişte açılış ve en az ücret yeniden ödenir; her yolculuk 1 ORS sorgusu (önbellekli). Köprü / otoyol ücreti dahil değil.
- **Tarife güncelleme:** Ücretler kodda yazılı değildir; İBB'nin tarife PDF'lerinden okunur (`Services/FareTariffs.cs`, PdfPig ile metin, bölüm başlıkları ve satır düzeniyle tablo). Projeyle son bilinen tarife gelir (`Data/tarife/*.pdf`). `TariffService` açılışta ve sonra günde bir kez İBB'nin "Ücret Tarifeleri" sayfasına bakar, PDF bağlantılarını yazısından bulur (adresleri her kararda değişir), değişen PDF'i indirip okur ve `App_Data/tarife`'ye kaydeder; tarife değişince kod değiştirmek gerekmez. Yeni PDF okunamazsa (İBB düzeni değiştirdiyse) son okunan tarifeyle devam edilir ve sayfanın altında uyarı çıkar. Geçerlilik tarihi PDF'ten okunup ekranda yazar.
- **Geri al / yinele:** Aramalar arasında tarayıcıdaki geri-ileri gibi gezinme.
- **Favoriler:** Rotalar JSON dosyasına kaydedilir.

## Süreler nereden geliyor?

| Ulaşım | Durak arası süre | Trafik |
|---|---|---|
| Metro, tramvay, füniküler, teleferik | Metro İstanbul'un hat sayfasındaki resmî sefer süresi ÷ istasyon arası sayısı | Etkilenmez |
| F2 (Karaköy–Tünel) | İETT işletiyor, Metro İstanbul'da yok. İETT'nin hat sayfasındaki resmî "Tek yön sefer süresi: 1 dk" (`baglantilar.csv`; İETT GTFS'inde hat tanımlı ama seferi yok) | Etkilenmez |
| Marmaray, M11 | Ulaştırma Bakanlığı'nın açıkladığı süreler (Marmaray Halkalı–Gebze 108 dk; M11 bölüm bölüm: Halkalı'dan Havalimanı 30, Göktürk 43, Kağıthane 54, Gayrettepe 57 dk), durak aralarına İBB konumlarından kuş uçuşu mesafeyle orantılı bölünür (konum yoksa eşit). TCDD'nin sefer sistemi giriş istediği için canlı okunamıyor; ekranda "canlı değil" notu var | Etkilenmez |
| Otobüs, metrobüs | İETT'nin resmî sefer verisi (GTFS): binilen seferin kendi süresi (sabah / akşam farklı), duraklar arasına kuş uçuşu mesafeyle orantılı bölünür (resmî veride ara durak saati yok) | Süre × (1 + indeks/100) ÷ (1 + son 28 günün ortalaması/100); indeks şimdi aranıyorsa canlı ölçüm, ileri saatte o gün türü ve saatin olağan değeri. İETT GTFS'teki sefer süresi gün boyu aynı (2.687 güzergâhın hepsinde 08:00 ve 18:00 seferi 12:00'dekiyle aynı süre), yani ortalama trafiği temsil ediyor; bu yüzden sadece ortalamadan sapma eklenir. 28 günlük geçmiş alınamazsa son 24 saatin ortalaması |
| Minibüs, dolmuş | Resmî süre yok: İBB'nin resmî güzergâh ve duraklarında OpenRouteService'in trafiksiz araç süresi, en fazla 15 km/sa hızla (bkz. *Hız sınırları*). Ekranda "tahmini" notuyla | Süre × (1 + indeks/100) (indeks, trafiksiz süreye göre yüzde kaç uzun sürdüğünü gösterir; şimdi canlı, ileri saatte olağan değer) |
| Vapur | Şehir Hatları'nın resmî sefer tarifesi: her iskele arası, o hattın seferlerindeki saat farklarının ortancası (iskelede bekleme dahil). Bugün tarifeye göre çalışmayan hat (ör. sadece hafta sonu olan) rotalarda kullanılmaz. Tarifede süresi yayımlanmayan hatlar (Kartal–Adalar; iki iskeleli Kadıköy–Beşiktaş ve Kadıköy–Kabataş, bunların kalkış saatleri resmî) eski elle yazılmış süreyle kalır; ekranda "doğrulanmadı" notu var. Eski süresi de olmayan iki iskeleli hatlar (Üsküdar–Aşiyan, Beykoz–Sarıyer, Küçüksu–İstinye, İstinye–Çubuklu) rotalarda yok | Etkilenmez |
| Yürüme | OpenRouteService yaya yolu mesafesi (OpenStreetMap) ÷ 4 km/sa, yukarı yuvarlanır; en fazla 10 dk | Etkilenmez |

**Durakta bekleme** = durağa gelen ilk aracın saati − durağa varış saati (`Timetable`, `DepartureBoard`):

| Ulaşım | Aracın durağa geliş saati |
|---|---|
| Otobüs, metrobüs | İETT GTFS sefer saatleri. Resmî veride her seferin yalnızca ilk duraktan kalkışı ve son durağa varışı var, ara durakların saati yok. Ara durağa geliş = kalkış + o seferin kendi süresi × (o durağa kadarki kuş uçuşu mesafe ÷ toplam) (sabah 40 dk süren seferle akşam 80 dk süren sefer ara duraklara farklı saatlerde gelir). Formülle hesaplandığı ekranda yazılı |
| Vapur | Şehir Hatları tarifesinde her iskeleden kalkış saati (doğrudan resmî) |
| Metro, tramvay, füniküler, teleferik | Sefer saatleri yayımlanmıyor. Metro İstanbul'un hat sayfasındaki işletme saatleri ve sefer sıklığından ("06.00 - 00.00", "5 Dakika (Pik Saatte)"): her iki uçtan ilk tren açılışta, sonra bu aralıkla kalkıyor sayılır; istasyona geliş = kalkış + yol süresi. Sıklık çoğu hatta pik saat için yazılı, pik dışında bekleme daha uzun olabilir (ekranda yazılı). İşletme saati dışında hat kullanılmaz (gece metro yok). Güne özel saatler okunur (T3; M5'in hafta sonu kesintisiz gece metrosu); teleferikte yaz / kış ayları yazmadığı için en geniş aralık alınır |
| F4 | Sayfasında işletme saati yazmıyor: Metro İstanbul'un açılış duyurusundaki 06:00–00:00, 8 dk (2022) kullanılır, trenler diğer raylılar gibi hesaplanır |
| F2 | İETT'nin sitesinde sefer saati ya da sıklığı yayımlanmıyor (GTFS'te seferi yok). Time Out İstanbul'daki 5 dk aralık, pazartesi–cumartesi 07:00–22:45, pazar 07:30–22:45 kullanılır (Moovit: 5–7 dk, 07:00–22:45); trenler diğer raylılar gibi hesaplanır. Kullanıcının kararı; resmî değil, ekranda yazılı |
| M11 | İşletmecinin (TCDD) saatleri okunamıyor. İstanbul Havalimanı'nın sitesindeki 20 dk aralık ve 06:00–00:00 kullanılır (kullanıcının kararı; resmî işletmeciden değil, ekranda yazılı) |
| Marmaray | Resmî sitesi (marmaray.gov.tr) sertifika hatası yüzünden okunamıyor. Haberlerde "15 dakikada bir, Ataköy–Pendik arası 8 dakikada bir" yazıyor (resmî değil): ekranda "8–15 dk bekleme" yazar, süreye ortası (11,5 dk) eklenir (kullanıcının kararı). Çalışma saatleri de haberlerden (resmî değil): uçtan ilk kalkış Halkalı 05:58 / Gebze 06:05, son kalkış Halkalı 23:28 / Gebze 23:20 (3 Mayıs 2026'dan beri her gün olan gece seferleri). Bir istasyonda tren uçtan kalkış + trenin oraya varma süresinde geçer; ilk trenden önce gelen ona kadar bekler, son trenden sonra Marmaray kullanılmaz |
| Minibüs, dolmuş | Sefer saati ya da sıklığı yok: her binişe 10 dk tahmini bekleme eklenir (kullanıcının kararı; ekranda "tahmini"). 23:00–06:00 arası binilmez |

Gece yarısını geçen seferler için dünün tarifesine de bakılır (dünün 24:20'si bugünün 00:20'si). Aktarmadaki yürüme süresi zaten ayrı bir adım (OpenRouteService). Saati bilinen araca aktarmada en az 3 dk pay bırakılır (kullanıcının kararı): otobüsün ara durağa geliş saati tahmini olduğu için 0–1 dk'lık aktarmalar gerçekte çoğunlukla kaçar; İETT verisinde resmî en az aktarma süresi yok. Aynı hatta ters yöne dönmek (bir durak gidip geri gelmek) yeni biniş sayılır: inip karşı yöndeki aracı beklemek gerekir. "Az aktarmalı" rotaları bulmak için kullanılan 20 / 60 dk'lık aktarma cezaları yalnızca seçim içindir, ekrandaki süreye eklenmez.

**Hız sınırları** (`SpeedLimits`): Kaynaktaki süre bu hızlardan hızlı çıkan bağlantı gerçekçi sayılmaz (kullanıcının kararları; otobüs / metrobüs için Karayolları Trafik Yönetmeliği 100. madde: otoyolda otobüs ve minibüs en fazla 100 km/sa; resmî metnin güncel hâli doğrulanamadı, ikincil kaynaklardan). Ekranda "tahmini" yazar.

| Araç | Sınır | Sınırı aşan bağlantının süresi | Bugünkü veride |
|---|---|---|---|
| Minibüs, dolmuş | 15 km/sa | 15 km/sa ile | 13.126 minibüs, 40 dolmuş bağlantısı |
| Yürüme | 4 km/sa | 4 km/sa ile | 1.844 bağlantı |
| Otobüs, metrobüs | 100 km/sa | o aracın verideki ortalama hızıyla (otobüs ~21,8 km/sa) | 10 otobüs bağlantısı |

OpenRouteService'in de gerçekçi olmayan cevapları elenir: ≤ 2 sn süren ama 10 m'den uzak çift ya da yolu kuş uçuşundan kısa çift (minibüste ≤ 2 sn'lik cevaplar da; istisna: İBB'nin aynı yeri iki adla kaydettiği duraklar. İki durak 40 m içindeyse parça eklenir, hat orada kopmaz; graftaki konumları uzak görünürse süreyi hız sınırı verir ve "tahmini" yazar). İBB'nin çizgisini parça parça verdiği hatlarda (ARN7'nin dönüş halkası) uç uca değen parçaların sınır durakları birbirine bağlanır. Aynı kodu taşıyan ama birbirine hiç değmeyen güzergâhlar ayrı minibüs olduğu için kendi güzergâh adını alır: "A71 (Bakırköy-Ataköy-Y.Bosna Metro)" ve "A71 (Ataköy-Şirinevler Metro-Ataköy Plus AVM Ring)"; böylece aktarma ekranda "A71 → A71" görünmez. Dolmuş ücreti yine hat koduyla bulunur.

Tarife günlerinde bilinen sınırlar:
- İETT duyurusundaki hatlara özel istisnalar ("144H ... iş günü tarifesiyle çalışacaktır") okunmaz; bütün hatlar duyurudaki tarifeyle sayılır.
- Şehir Hatları'nın bayram duyuruları okunmaz; vapurda yalnızca "tam gün resmî tatil = pazar tarifesi" kuralı uygulanır.
- İETT'nin GTFS verisindeki tarife günleri (calendar) 16 Mart – 31 Aralık 2026 için geçerli. İETT yenisini yayımlayınca program günlük indirmede alır; yayımlanmazsa açılışta uyarı yazılır ve eski günler kullanılır.
- İETT verisinde hat kodu her zaman tek hat değil. Raylı hatla aynı kodlu otobüsler var ("M5": M5 metrosuna alternatif Samandıra–Üsküdar otobüsü; M7, M8, F1, T2 de): bunlar "M5 (İETT)" adıyla ayrı hat sayılır. AVR1, AVR2, AND2Y gibi ek sefer kodlarında onlarca ayrı güzergâh (okul, adliye, garaj seferleri; AVR1'de 149) aynı kodu taşıyor: her güzergâh kendi adını alır, "AVR1 (Bakırköy Adliyesi – Mahmutbey)". Durak adında tire olabildiği için ("Gönül Sok - Şehit Bayram Aksu" tek durak) güzergâh adı, aynı koddaki dönüş güzergâhının adından ("Y - X"), o yoksa İETT'nin durak listesindeki adlardan iki uca ayrılır: "AND2Y (Anadolu Adalet Sarayı – Gönül Sok - Şehit Bayram Aksu)". Aynı ad kalsaydı graf bunları tek araç sanıp ortak durakta aktarmasız, beklemesiz geçerdi. İETT duyuruları yine koddan ("M5", "AVR1") eşleşir.

Vapur tarifesinde bilinen sınırlar: gece seferleri (tarifedeki "GECELER" tabloları) rotalara alınmaz; iki iskeleli hatların tarifesinde yalnızca kalkış saatleri olduğu için yolculuk süresi okunamaz (kalkış saatleri okunur; süre eski elle yazılmış süre, yoksa hat eklenmez); sefer saatinin yanındaki yıldızlı dipnotlar ("* Cumartesi, pazar yapılmaz") okunmaz, o seferler tablonun bütün günlerinde sayılır. Özel işletmelerin vapurları (Dentur Avrasya, Turyol; ör. Üsküdar–Beşiktaş) grafta yok: Dentur'un sitesinde saatler yalnızca bilet kutusunda tarayıcıda yükleniyor, aracı sitelerin saatleri birbirini tutmuyor. Sonuç sayfasında not olarak yazar.

İstasyon içi aktarma: aynı istasyonda iki hattın İBB noktası 10 m'den uzaksa aralarındaki yaya yolu OpenRouteService'ten alınır ve aktarmaya eklenir (3 dk aktarma payını kapsar). ORS istasyonun içini bilmediği için yolu kuş uçuşunun 3 katından uzunsa (rayın etrafından dolaşmış; eşik bizim, resmî değil) süre kullanılmaz, ekranda "istasyon içi yürüme bilinmiyor" yazar (Ayrılık Çeşmesi, İkitelli Sanayi, Kirazlı, Yenibosna, Boğaziçi Ü.-Hisarüstü).

Eşit süreli rotalar: Dijkstra aynı sürede önce daha az aktarmalı, sonra daha az yürümeli yolu seçer; kartlarda aynı dakikadaki rotalardan az aktarmalı / az yürümeli önce gelir. Bilinen sınır: trafik katsayısı binilen aracın süresini uzatır ama sonraki duraklardaki tarife geçiş saatini kaydırmaz; bu yüzden aynı otobüse aktarmayla ya da yürüyerek arkadan yetişen yol birkaç saniye önde görünebilir (ör. Üsküdar → Burhaniye'de 11C'ye bir önceki durak Horhor'dan binmek). Fark birkaç dakikanın altında kaldığı için düzeltilmedi.

## Klasör yapısı

| Klasör | İçerik |
|---|---|
| `DataStructures/` | Kendi yazdığımız veri yapıları: `Graph`, `MyStack`, `MyQueue`, `MinHeap`, `Trie` |
| `Algorithms/` | `Bfs`, `Dijkstra` (A* tahminiyle), `LowerBound` (A* tahmini), `PathBuilder`, `Sorting` (merge sort, quick sort), `Searching` (binary search, lower bound), `BestOrder` |
| `Services/` | Rota ve gezi planlama, arama geçmişi, yapay zekâ; resmî veriyi okuyanlar (`IettGtfsService`, `MetroLinesService`, `RailStationsService`, `MinibusService`, `PierService`, `FerryTimetableService`, `HolidayService`, `OrsMatrixService`); bu veriyi grafa uygulayanlar (`RailNetworkBuilder`, `BusNetworkBuilder`, `MinibusNetworkBuilder`, `FerryNetworkBuilder`, `WalkingNetworkBuilder`, `StatedTripTimes`); canlı durum (`MetroStatusService`, `FerryStatusService`, `IettStatusService`, `TrafficService`) |
| `Models/` | `Connection`, `RouteResult`, `RouteLeg`, `RouteQuery`, `Place`... |
| `Pages/` | `Index` (arama formu), `Result` (rota kartları) |
| `Data/` | Başlangıç grafı (`duraklar.csv`, `baglantilar.csv`; açılışta resmî verilerle güncellenir), `yerler.csv`, `semtler.csv` |
| `App_Data/` | İndirilen veriler ve OpenRouteService önbelleği (git'e gönderilmez) |
| `tools/CreateMyRoute.DataGen/` | Başlangıç CSV'lerini üreten program |
| `CreateMyRoute.Tests/` | Birim testleri (xUnit, 342 test) |
| `CreateMyRoute.Benchmarks/` | Performans ölçüm programı |

Her dosyanın başında o dosyada hangi kodların olduğunu anlatan bir "İçindekiler" açıklaması var.

## Veri kaynakları

| Kaynak | Ne için | Ne zaman okunur |
|---|---|---|
| [İBB Açık Veri: İETT GTFS Verisi](https://data.ibb.gov.tr/dataset/iett-gtfs-verisi) | Otobüs ve metrobüs hatları, durakları, sefer süreleri, seferlerin tarife günleri (calendar) | Günde bir indirilir |
| [Metro İstanbul: Hatlarımız](https://www.metro.istanbul) | Raylı hatların istasyonları ve resmî sefer süreleri | Açılışta |
| [İBB Açık Veri: Raylı Sistem İstasyon Noktaları](https://data.ibb.gov.tr/dataset/rayli-sistem-istasyon-noktalari-verisi) | İstasyon konumları (aynı adlı iki istasyon aynı yer mi?) | Açılışta |
| İBB Açık Veri: Minibüs / Taksi Dolmuş Hatları ve Durakları | Minibüs ve dolmuş güzergâhları ve durakları | Günde bir indirilir |
| [Şehir Hatları: Seferler](https://sehirhatlari.istanbul/tr/seferler) | Vapur hatları, uğradıkları iskeleler, iskele arası süreler ve çalıştıkları günler | Günde bir indirilir |
| [Diyanet İşleri Başkanlığı: Resmi Tatiller](https://vakithesaplama.diyanet.gov.tr/) | Bu yılın resmî tatil günleri (arefe yarım gün) | Günde bir indirilir |
| [İBB Açık Veri: Deniz Ulaşım İstasyonları](https://data.ibb.gov.tr/dataset/deniz-ulasim-istasyonlari-vektor-verisi) | İskele konumları (iskeleden yürüme aktarması; aynı adlı istasyondan 400 m'den uzak iskele ayrı durak olur) | Günde bir indirilir |
| [OpenRouteService](https://openrouteservice.org) (OpenStreetMap verisi) | Yürüme ve minibüs / dolmuş süreleri; arabayla yol (yol tarifi, her yeni başlangıç–varış için) | Diskte saklanır, 30 günde bir yenilenir |
| [OpenStreetMap Overpass API](https://overpass-api.de) | Gezi yerlerinin adı ve konumu (`yerler.csv`'deki yeni 465 yer ve 2.500 market şubesi) | Bir kez alındı (12 Aralık 2026; marketler 13 Aralık 2026), dosyada sabit |
| OpenStreetMap Overpass API (ilçe sınırları, `admin_level=6`) | Gezi yerlerinin ilçesi (`yerler.csv`, `Ilce`) | Bir kez alındı (12 Aralık 2026), dosyada sabit |
| OpenStreetMap Overpass API (`opening_hours`) | 96 gezi yerinin açılış saati (`acilis-saatleri.tsv`); eksik ya da eski olabilir | Bir kez alındı (12 Aralık 2026), dosyada sabit |
| [OpenStreetMap](https://www.openstreetmap.org/copyright) harita karoları (`tile.openstreetmap.org`) | Rota haritasının altlığı (tarayıcı doğrudan çeker) | Harita açılınca |
| [İBB Toplu Ulaşım Hizmetleri: Ücret Tarifeleri](https://tuhim.ibb.gov.tr/ucret-tarifeler/) | Taksi, İstanbulkart, minibüs ve taksi dolmuş ücret tarifeleri | PDF'ler günde bir kez indirilip okunur (`TariffService`, `FareTariffs.cs`); projede son bilinen kopya (`Data/tarife`) |
| [Open-Meteo](https://open-meteo.com) (CC BY 4.0) | Yola çıkış saatinde hava durumu | Her aramada, 30 dk önbellek |
| [OpenStreetMap Nominatim](https://nominatim.openstreetmap.org) | Yazılan adresin konumu (OpenRouteService'in adres araması İstanbul'da cadde / kapı numarası bulamıyor, ilçe ortasını veriyordu) | Adres başına bir kez, `App_Data/adresler.json`'da 30 gün; saniyede en fazla 1 istek (kullanım kuralı) |
| Ulaştırma ve Altyapı Bakanlığı açıklamaları | Marmaray ve M11 sefer süreleri | Kodda sabit (canlı kaynağı yok) |
| Haberler (Milliyet, Karar, BirGün, CNBCE) | Marmaray bekleme aralığı ve ilk / son sefer saatleri (resmî değil) | Kodda sabit; değişirse `StatedTripTimes.Hours` elle güncellenir |
| [Metro İstanbul: F4 açılış duyurusu](https://www.metro.istanbul/en/announcement/detail/f4-bogazici-universityhisarustu-asiyan-funicular-line-is-commissioned) | F4 işletme saati ve sıklığı (hat sayfasında yazmıyor) | Kodda sabit |
| [İstanbul Havalimanı: Toplu taşıma](https://www.istairport.com/en/airport/airport-transportation/urban-transportation/public-transportation) | M11 işletme saati ve sıklığı (resmî işletmeci değil) | Kodda sabit |
| [Metro İstanbul: Sefer Durumları](https://www.metro.istanbul) | Kapalı hat ve istasyonlar; rotada hat etiketinin resmî rengi (M4 pembe, M2 yeşil...; rengi yayımlanmayan otobüs, Marmaray, M11, F2 mavi kalır) | Her aramada, 10 dk önbellek |
| [Şehir Hatları: Duyurular](https://sehirhatlari.istanbul/tr/duyurular) | İptal edilen vapur hatları ve saatleri | Her aramada, 1 dk önbellek |
| [İETT: Duyurular](https://iett.istanbul/announcement/Index) | Çalışmayan otobüs / metrobüs hatları, kapalı hat parçaları, uğranmayan duraklar | Her aramada, 1 dk önbellek; tüm liste bir kez, sonra sadece yeni duyurular indirilir |
| [İBB Trafik İndeksi](https://data.ibb.gov.tr/dataset/trafik-indeks-degeri-web-servisi) | Canlı yoğunluk puanı; son 28 günün saatlik indeksi (olağan trafik, süre aralığı) | Canlı: her aramada, 5 dk önbellek. Saatlik geçmiş: günde bir istek, diskte `App_Data/trafik-profil.json` |

Yürüme ve minibüs / dolmuş süreleri: © openrouteservice.org by HeiGIT, harita verisi © OpenStreetMap katkıcıları.

**Aynı adlı duraklar:** Grafta aktarma, aynı durak adı üzerinden olur. Bu yüzden aynı adlı duraklar konumlarına bakılarak birleştirilir: 400 m'den yakınsa aynı durak (yolun iki yakası, M3 ve M9 "İkitelli Sanayi"), uzaksa hat ya da durak koduyla ayrılır (T3 "Çarşı" ile M5 "Çarşı" 7 km uzakta; şehirde 18 ayrı "Atatürk Caddesi" durağı var). Zincirleme yok: bir durak bir gruba ancak gruptaki **bütün** duraklara 400 m'den yakınsa girer (yol boyunca 300 m arayla dizilmiş aynı adlı duraklar tek durak olmaz). Aynı seferde art arda gelen aynı adlı iki durak da birleştirilmez (ring hatlar).

## Ödev gereksinimleri nerede?

| Gereksinim | Dosya | Nerede kullanılıyor |
|---|---|---|
| Graf | `DataStructures/Graph.cs` | Duraklar düğüm, hatlar kenar (komşuluk listesi) |
| Trie | `DataStructures/Trie.cs` | Yazarken durak önerisi |
| BFS | `Algorithms/Bfs.cs` | En az duraklı rota (BFS), en az aktarmalı rota (0-1 BFS) |
| Dijkstra | `Algorithms/Dijkstra.cs` | En hızlı rota (durakta bekleme dahil, az aktarmalı için aktarma cezalı), alternatif rotalar, gezi süreleri |
| A* (Dijkstra + alt sınır tahmini) | `Algorithms/LowerBound.cs`, `Dijkstra.FindFastest(estimate)` | Rota kartlarında: hedefe kalan süre en az kuş uçuşu mesafe ÷ graftaki en yüksek hız (bugün 91 km/sa, 15F Kadıköy → Rıhtım); tahmin gerçek süreyi aşmadığı için sonuç Dijkstra'yla aynı, daha az durum açılır |
| Çok kriterli rota | `Services/RoutePlanner.cs` | Farklı stratejilerin adayları 7 ölçüte göre sıralanır |
| Kapalı yollar (dinamik kenar kaldırma) | `DataStructures/Graph.cs` (`RemoveLine`, `CloseStop`, `RemoveLineSegment`, `CloseLineAt`) | Metro İstanbul, Şehir Hatları ve İETT verisiyle |
| Canlı yoğunluk puanı | `Services/TrafficService.cs`, `Graph.WithTraffic` | İBB trafik indeksi |
| Merge sort | `Algorithms/Sorting.cs` | Rotaları ölçüte göre sıralamak (kararlı olduğu için) |
| Quick sort | `Algorithms/Sorting.cs` | Durak adlarını alfabetik sıralamak |
| Binary search | `Algorithms/Searching.cs` | Yazılan adı gerçek durak adına çevirmek (`StopIndex`); `LowerBound` ile durağa gelen ilk aracı bulmak (`Timetable`) |
| Sefer saatleri tablosu | `DataStructures/Timetable.cs`, `Services/DepartureBoard.cs` | (hat, durak, sonraki durak) → sıralı geçiş saatleri; durakta bekleme (otobüs: `BusNetworkBuilder`, vapur: `FerryNetworkBuilder`, raylı: `RailNetworkBuilder.AddTrains`) |
| Stack | `DataStructures/MyStack.cs` | Rotayı sondan başa toplayıp düzeltmek (`PathBuilder`), geri al / yinele (`SearchHistory`) |
| Queue | `DataStructures/MyQueue.cs` | BFS ve 0-1 BFS (iki kuyruk: bu tur / sonraki tur) |
| Öncelik kuyruğu | `DataStructures/MinHeap.cs` | Dijkstra |
| CSV | `Services/CsvLoader.cs`, `PlaceStore.cs`, `AreaStore.cs`, `IettGtfsService.cs` | Durak, bağlantı, yer, semt ve İETT verisi |
| JSON | `Services/FavoriteStore.cs`, `SearchHistory.cs`, `OrsMatrixService.cs`, canlı veri servisleri | Favoriler, arama geçmişi, OpenRouteService önbelleği, İBB GeoJSON ve trafik cevapları |
| Arayüz (bonus) | `Pages/` | Razor Pages web arayüzü |

## Karmaşıklık tablosu

**Kısaltmalar:**

| Harf | Anlamı | Bu projede |
|---|---|---|
| V | Durak sayısı | 12.530 |
| E | Bağlantı sayısı | 114.192 |
| S | Dijkstra / 0-1 BFS durum sayısı: (durak, binilen hat, yürüyerek mi gelindi) | en fazla 59.512 (11.163 duraklı eski grafta ölçüldü) |
| T | Durumlar arası geçiş sayısı | en fazla 2,1 milyon (eski grafta ölçüldü) |
| n | Yapıdaki eleman sayısı | |
| L, w | Adın harf ve kelime sayısı | |
| P, M | Yazılan ön ekin uzunluğu, önek altında gezilen düğüm sayısı | |
| d, D | Kapanan durağın bağlantı sayısı, komşularının en büyük bağlantı sayısı | |
| k | Seçilen gezi yeri sayısı | ≤ 5 |

Durumda "yürüyerek mi gelindi" bilgisi, art arda iki yürümeyi engellemek için tutulur: yürüyerek varılan duraktan yeniden yürünmez.

"Amortize O(1)": dizi dolunca 2 katına büyür, o işlem O(n) sürer; ama bu seyrek olduğu için ortalaması O(1)'dir.

### Veri yapıları: işlem işlem

| Yapı | İşlem | Metot | Zaman | Ek bellek |
|---|---|---|---|---|
| **MyStack** (dizi) | push | `Push` | O(1) amortize | O(1) |
| | pop | `Pop` | O(1) | O(1) |
| | peek | `Peek` | O(1) | O(1) |
| | arama | yok (gerekmedi; yapılsaydı O(n)) | | |
| | temizleme | `Clear` | O(n) | O(1) |
| | kopyalama | `ToArray` | O(n) | O(n) |
| **MyQueue** (bağlı liste) | enqueue | `Enqueue` | O(1) | O(1) (yeni düğüm) |
| | dequeue | `Dequeue` | O(1) | O(1) |
| | peek | `Peek` | O(1) | O(1) |
| | arama | yok (gerekmedi; yapılsaydı O(n)) | | |
| **MinHeap** (dizi, ikili yığın) | ekleme | `Push` | O(log n), dolunca büyüme amortize | O(1) |
| | en küçüğü silme | `Pop` | O(log n) | O(1) |
| | en küçüğe bakma | `Peek` | O(1) | O(1) |
| | herhangi bir elemanı arama / silme | yok: Dijkstra eski kaydı silmez, çıkınca `done` ile atlar (tembel silme) | yapılsaydı O(n) | |
| **Trie** | ekleme | `Insert` | O(L · w): her kelime başından bir anahtar | O(L · w) düğüm |
| | arama | `Contains` | O(L + o düğümdeki ad sayısı) | O(L) |
| | önek arama | `StartsWith` | O(P + M) | O(sonuç sayısı) |
| | silme | yok: duraklar açılışta bir kez eklenir | | |
| **Graph** (komşuluk listesi) | durak ekleme | `AddStop` | O(1) | O(1) |
| | bağlantı ekleme (iki yön) | `AddConnection` | O(1) amortize | O(1) |
| | tek yönlü bağlantı ekleme | `AddDirected` | O(varış durağının bağlantı sayısı): ters yön var mı diye bakılır | O(1) |
| | arama | `HasStop`, `GetNeighbors` | O(1) | O(1) |
| | durak silme | `RemoveStop` | O(d + komşuların bağlantıları) | O(1) |
| | hat / araç türü silme | `RemoveLine`, `RemoveVehicle` | O(V + E) | O(1) |
| | durak kapatma | `CloseStop` | O(d · (d + D)) | O(d²) yeni bağlantı |
| | kopyalama | `Clone` | O(V + E) | O(V + E) |
| | kapanış uygulama | `WithClosures` | O(V + E) + kapanışlar | O(V + E) |
| | bugün seferi olmayan bağlantıları çıkarma | `WithoutLinks` | O(V + E) (her bağlantı HashSet'te O(1) aranır) | O(V + E) |
| | trafik uygulama (araç türüne göre katsayı) | `WithTraffic` | O(V + E) | O(V + E) |
| | hat listesi | `GetLines` | O(E) | O(E) |
| **StopIndex** (sıralı liste) | kurma | kurucu (`QuickSort`) | O(n log n), açılışta bir kez | O(n) |
| | arama | `Resolve` (`BinarySearch`) | O(log n) | O(1) |
| | ekleme / silme | yok (sıralı listede O(n) olurdu) | | |
| **SearchHistory** (iki MyStack) | yeni arama | `Visit` | O(1) + ileri yığınını temizleme O(n) | O(1) |
| | geri al / yinele | `Undo` / `Redo` | O(1) | O(1) |
| **FavoriteStore** (JSON dosyası) | ekleme / silme / listeleme | `Add` / `Remove` / `GetAll` | O(f): dosya okunup yazılır (f = favori sayısı) | O(f) |

### Algoritmalar

| Algoritma | Metot | Zaman | Bellek |
|---|---|---|---|
| BFS: en az durak | `Bfs.FindFewestStops` | O(V + E) | O(V) |
| 0-1 BFS: en az aktarma | `Bfs.FindFewestTransfers` | O(S + T) | O(S) |
| Dijkstra: en hızlı rota | `Dijkstra.FindFastest` | O(T log T) | O(T) |
| Dijkstra: bir duraktan bütün duraklara | `Dijkstra.AllTimesFrom` | O(T log T) | O(T) |
| A* tahmini kurma | `LowerBound.Build` | O(V + E): her bağlantının hızı bir kez | O(1) (konumlar dışarıdan) |
| A* tahmini (durak başına) | `LowerBound` | O(1), aramada önbellekli | O(açılan durak) |
| Yolu toparlama | `PathBuilder.Build` | O(p), p = rotadaki bağlantı sayısı | O(p) |
| Merge sort | `Sorting.MergeSort` | O(n log n), kararlı | O(n) |
| Quick sort | `Sorting.QuickSort` | Ortalama O(n log n), en kötü O(n²) | O(log n) |
| Binary search | `Searching.BinarySearch` | O(log n) | O(1) |
| Durağa gelen ilk araç | `Searching.LowerBound`, `Timetable.Next`, `DepartureBoard.Board` | O(log s), s = o bağlantıdan geçen sefer sayısı | O(1) |
| Geçiş saatlerini kurma | `BusNetworkBuilder.AddPasses` | O(sefer × durak); ilk aramada bir kez sıralama O(n log n) | O(sefer × durak) (hafta içi ~2,3 milyon geçiş) |
| Rotanın beklemeleri | `RouteResult.Schedule` | O(p log s) | O(p) |
| Trenlerin geçiş saatleri | `RailNetworkBuilder.AddTrains` | O(gün × 2 yön × sefer × istasyon) | aynı |
| Gezi sırası (dal ve sınır) | `BestOrder.Find` | En kötü O(k! · k), k ≤ 5 | O(k) |
| Rota seçenekleri | `RoutePlanner.Plan` | 6 Dijkstra + 2 BFS (paralel) + en fazla 4 Dijkstra (alternatif; gezi parçalarında aranmaz) → O(T log T) | O(T) |
| Gezi rotası | `TourPlanner.PlanTour` | (k+1) × `AllTimesFrom` + `BestOrder` + her parça için `Plan` (k+1 parça) → O(k · T log T) | O(T) |
| Gezi yeri önerisi | `TourPlanner.FindCandidates` | 2 × `AllTimesFrom` + sıralama → O(T log T) | O(T) |
| Hat parçası kapatma | `Graph.RemoveLineSegment` | O(V + E) (hat üzerinde BFS; yön verilirse yön için bir BFS daha) | O(V) |
| Hattın bir durağa uğramaması | `Graph.CloseLineAt` | O(d), d = durağın bağlantı sayısı; yön verilirse O(V + E) | O(d); yön verilirse O(V) |
| Yürüme adayları (ızgara) | `WalkingNetworkBuilder.Candidates` | O(V · yakındaki durak): 1 km'lik hücrelere bölünür, her durak sadece komşu hücrelere bakar | O(V) |
| Durağın güzergâh üstünde olup olmadığı | `MinibusNetworkBuilder.OnRoute` | O(çizgi noktası · yakındaki durak) (~100 m'lik ızgara) | O(durak) |
| CSV yükleme | `CsvLoader.LoadGraph` | O(V + E) | O(V + E) |
| Canlı veri okuma | `MetroStatusService`, `FerryStatusService`, `IettStatusService`, `TrafficService` | O(cevap boyutu); önbellekteyken O(1) | O(cevap boyutu) |

**Dijkstra'da budama:** Bir durağa araçla daha önce varılmışsa, oraya daha geç varan durumdan yürüme bağlantısı açılmaz (hattı farklıysa ileride en fazla bir aktarma cezası kadar fark eder): erken varan yolcu aynı yürüyüşü daha erken yapar. Sonuç değişmez. Durakta bekleme eklenmeden önceki budama daha güçlüydü: her aktarmaya sabit 5 dk eklendiği için bir durağa geç varan durumun tamamı atlanabiliyordu. Beklemeyle bu artık doğru değil: geç varıp aynı otobüste oturmaya devam eden yolcu beklemediği için, erken varıp o otobüsü durakta bekleyenden önde olabilir. Bu yüzden aramalar 2-4 kat yavaşladı (Aralık 2026, aynı makinede: Taksim → Bakırköy 0,7 sn → 2,9 sn, Kadıköy → Mecidiyeköy 2,0 sn → 2,5 sn). Aşağıdaki ölçüm tabloları bekleme eklenmeden önce alındı.

## İteratif mi, rekürsif mi?

| Algoritma | Metot | Yöntem | Neden | Çağrı yığını derinliği |
|---|---|---|---|---|
| BFS, 0-1 BFS | `Bfs.*` | İteratif | Kuyruk (`MyQueue`) zaten "sıradaki"yi tutar; rekürsiyon gerekmez | O(1) |
| Dijkstra | `Dijkstra.*` | İteratif | Öncelik kuyruğu (`MinHeap`) her adımda en yakını verir; döngüyle doğal yazılır | O(1) |
| Yolu toparlama | `PathBuilder.Build` | İteratif | Varıştan geriye gidip yığına (`MyStack`) koyar; rekürsif yazılsaydı derinlik rota uzunluğu kadar olurdu | O(1) |
| Merge sort | `Sorting.MergeSort` | Rekürsif (birleştirme adımı iteratif) | Böl ve yönet: listeyi ikiye bölüp her yarıyı aynı yöntemle sıralamak en doğal yazım | O(log n) |
| Quick sort | `Sorting.QuickSort` | Karma: küçük parça rekürsif, büyük parça döngü | Hep rekürsif olsaydı en kötü durumda derinlik O(n) olurdu; böylece en kötü durumda bile O(log n) | O(log n) |
| Binary search | `Searching.BinarySearch` | İteratif | Rekürsif yazılsaydı O(log n) yığın kullanırdı; döngüyle O(1) bellek | O(1) |
| Trie ekleme / arama | `Trie.InsertKey`, `Trie.Find` | İteratif | Harf harf aşağı inmek düz bir döngü | O(1) |
| Trie önek toplama | `Trie.Collect` | Rekürsif (derinlik öncelikli) | Alt ağacın her dalını gezmek rekürsif olarak en kısa yazılır | O(en uzun ad) |
| Gezi sırası | `BestOrder.Find` | Rekürsif (geri izleme) | Her adımda bir yer seçip kalanlar için aynı soruyu sormak; seçim geri alınıp diğeri denenir | O(k), k ≤ 5 |
| MinHeap yukarı / aşağı taşıma | `SiftUp`, `SiftDown` | İteratif | Her adımda tek bir ebeveyn ya da çocuğa gidilir; döngü yeterli | O(1) |
| Graf işlemleri | `Graph.*` | İteratif | Listeler üzerinde düz döngüler | O(1) |

## Birim testleri

`CreateMyRoute.Tests` projesinde **342 test** var, hepsi geçiyor. Visual Studio'da *Test → Test Gezgini → Tümünü Çalıştır* ya da komut satırında:

```
dotnet test CreateMyRoute.Tests
```

İnternet gerekmez; canlı veri servisleri gerçek cevaplardan alınmış örneklerle denenir.

| Dosya | Ne test ediliyor |
|---|---|
| `DataStructureTests.cs` | MyStack (LIFO, büyüme, boş yığın hatası), MyQueue (FIFO), MinHeap (rastgele 10.000 sayıda hep en küçüğü verir), Trie (önek, Türkçe karakter / büyük harf farkı, kelime başından arama) |
| `SortingSearchingTests.cs` | Merge sort ve quick sort: rastgele, sıralı, ters sıralı, hepsi eşit, boş, tek elemanlı girdide .NET'in sıralamasıyla aynı sonuç; merge sort kararlılığı; binary search (var olan / olmayan / boş liste) |
| `GraphTests.cs` | Bağlantının iki yönlü eklenmesi, hat silme, durak kapatma (araç durmadan geçer, yürüme kalır), kapanışların asıl grafı bozmaması, trafikte otobüsün uzayıp rotanın raylıya geçmesi |
| `RoutingTests.cs` | Elle kurulmuş küçük graflarda BFS, 0-1 BFS (yürüme aktarma sayılmaz), Dijkstra (aktarma cezası, `allow`, `cost`); `BestOrder`'ın bütün sıraları tek tek deneyen yöntemle aynı sonucu vermesi; gerçek veride rastgele yolculuklarda algoritmaların birbirini doğrulaması; `RoutePlanner` kartlarının geçerli ve birbirinden farklı olması |
| `ServiceTests.cs` | Geri al / yinele ve JSON'a yazıp okuma; yazılan adı durağa çevirme; Metro İstanbul cevabından kapalı hat / istasyon okuma; Şehir Hatları duyurusunun bugüne ait olup olmadığı, hangi hatları kapattığı ve saatli iptalde hangi saatlerde kapalı olduğu; trafik indeksinden puan ve katsayı |
| `RangeTests.cs` | Trafik geçmişinin gün türü + saate göre ortalama / en az / en çok olarak gruplanması; seçilen saatin olağan trafiği ve katsayıları; yolculuğun sonraki saatlerinde o saatin olağan trafiği (sefer tablosu, Schedule ve Dijkstra'nın bunu kullanması); canlı ölçümün 28 günlük ortalamayla karşılaştırılması; rotanın en iyi / en kötü süresi (karayolu trafiği, raylı sefer aralığı, Marmaray aralığı; aralıktan uzun beklemenin sabit kalması) |
| `IettStatusTests.cs` | Hattın sadece bir parçasını kapatma (diğer hatlar ve asıl graf bozulmaz); gerçek İETT duyuru metinlerinden (maraton, tören, yarış) kapanan metrobüs parçası, güzergâh dışı kalan duraklar, çalışmayan hatlar; duyurudaki yön ("Bakırköy yönünde" → sadece o yön kapanır, başlık cümlesinden taşınan yön, "gidiş yönünde" → iki yön); tarihlerin hat kodu sanılmaması; saat aralığı; bitişi duyurulmamış geçici değişikliğin sürmesi, dönüş duyurusuyla bitmesi; sitenin HTML'ini okuma |
| `RailNetworkTests.cs` | Metro İstanbul hat sayfasından istasyonlar ve sefer süresi; İBB istasyon konumları (inşaattakiler alınmaz); aynı adlı uzak istasyonların ayrılması (Çarşı), yakınların birleşmesi (İkitelli Sanayi); Marmaray'ın açıklanmış süresinin durak aralarına mesafeyle (konum yoksa eşit) bölünmesi |
| `BusNetworkTests.cs` | İETT dosyalarındaki bozuklukların düzeltilmesi (bozuk koordinat, iki kez kodlanmış Türkçe harf, büyük harfli ad); hat, durak dizisi ve ortalama sefer süresi; yolun iki yakasının tek durak olması, uzak aynı adlı durakların kodla ayrılması, yol boyunca zincirleme birleşmenin olmaması, aynı seferin art arda iki durağının ayrı kalması |
| `MinibusTests.cs` | İBB GeoJSON'undan hat ve durak; güzergâh üstündeki durakların sırası; ORS süresi olmayan parçanın eklenmemesi; aynı yerde iki adla kayıtlı durağın bağlanması (graf konumu uzaksa hız sınırı); parçalı çizginin birleşmesi; birbirine değmeyen aynı kodlu güzergâhların ayrı adı; minibüse trafiksiz süre katsayısı, otobüse tarife katsayısı; hız sınırları (minibüs 15 km/sa, metrobüs ortalama hız, yürüme 4 km/sa) |
| `PierTests.cs` | İBB GeoJSON'undan iskele noktaları (işletme adının atılması, Şehir Hatları iskelesinin seçilmesi, arabalı vapur iskelelerinin alınmaması, "Eyüp" → "Eyüpsultan"), graftaki iskelelerle eşleşme |
| `ServiceDayTests.cs` | Diyanet tablosundan resmî tatiller (yarım gün arefe, 1,5 günlük Cumhuriyet Bayramı); gerçek İETT bayram duyurularından tarih → tarife (bayram dışındaki günler dahil, gün adı tutmayan satır alınmaz, Ocak günü sonraki yıl); duyuru yoksa haftanın günü; vapurda tatil = pazar; İETT calendar dosyasından hattın günleri; o gün seferi olmayan bağlantıların grafdan çıkarılması |
| `WaitingTests.cs` | `LowerBound`; sonraki sefer, yön ayrımı (karşı yöne giden araç sayılmaz); ara durağa geliş seferin kendi süresiyle (sabah / akşam farklı); bilinmeyen hat, seferi kalmamış hat, gece yarısını geçen sefer (dünün tarifesi), yalnızca aralığı bilinen hat (Marmaray: ortası), Marmaray'ın istasyona göre ilk / son tren saati, gece dolmuş / minibüse binilmemesi, F4 / M11 saatleri, F2 (CSV hattı, duyurulan sıklık ve pazar saati), 3 dk aktarma payı, aynı hatta geri dönüşün yeni biniş sayılması, binilen seferin kendi yolculuk süresi, mesafeyle orantılı bölme; beklemenin Dijkstra'nın seçimini değiştirmesi; aktarmada yürüdükten sonra gelen ilk otobüs, aynı hatta devam edenin beklememesi; İETT seferlerinden ve vapur tarifesinden (gece yarısını geçen satır dahil) geçiş saatleri; Metro İstanbul sayfasından sefer sıklığı ve işletme saatleri (sitedeki farklı yazımlar, güne özel saatler, M5 gece metrosu, yaz / kış), trenlerin iki yönde açılıştan itibaren geçiş saatleri |
| `FerryTimetableTests.cs` | İki iskeleli hatta kalkış saatleri ve eski süreyle eklenmesi (süresi olmayanın eklenmemesi); Şehir Hatları tarife sayfasından iskele arası süre (ortanca, uğranmayan iskele, parantezli saat, gece seferleri alınmaz); tablo başlığından günler; bugün çalışmayan hatlar; vapur bağlantılarının grafa uygulanması (tarifede olmayan hattın kalması, istasyondan uzak iskelenin ayrı durak olması, eski hatların silinmesi) |
| `StationWalkTests.cs` | İstasyon içi aktarma: aynı istasyonda ayrı yerdeki hat noktası çiftleri (iki yön, aynı yerdekiler sorulmaz); uzun peron yürüyüşü treni kaçırtır, kısası 3 dk aktarma payının içinde kalır, süresi bilinmeyen çiftte yürüme 0 |
| `ChainTests.cs` | Gezi önerisinde zincirin yalnızca yola en yakın şubesi kalır; `yerler.csv`'nin isteğe bağlı `Zincir` ve `Ilce` sütunları okunur; ekranda "Ad (İlçe)" |
| `OpeningHoursTests.cs` | OpenStreetMap açılış saati okunur: 24/7, kapalı gün, öğle arası, gece yarısını geçen saat, resmî tatil (yok sayılır), okunamayan biçim; `acilis-saatleri.tsv` okunur |
| `RouteMapTests.cs` | Harita verisi: hat hat çizgiler, başlangıç / varış / aktarma işaretleri (yürüme aktarma sayılmaz), konumu bilinmeyen durak atlanır ve sayılır, gezilecek yer kendi durağında işaretlenir; öneri haritası (uğramadan giden rota, önerilen yerler durak durak, birden çok kategori) |
| `CarRouteTests.cs` | Arabayla yol: OpenRouteService GeoJSON cevabı okunur (konum sırası, süre, mesafe; yol yoksa null), önbellek anahtarı, haritada tek "Araba" çizgisi |
| `TaxiFareTests.cs` | Taksi ücreti taksimetre gibi: açılış + tamamlanan 100 m birimleri, trafiğin eklediği tam dakikalar üst uca, kısa yolda en az ücret, taksi türüne göre tarife, gezide her biniş ayrı (açılış ve en az ücret her seferinde) |
| `TransitFareTests.cs` | Toplu taşıma ücreti: aktarma basamakları ve 120 dk süre, metrobüs / Marmaray durak sayısına göre (aktarma sayılır, indirim almaz), vapur iskele çifti / deniz aktarması / Adalar / tabloda olmayan çift, ekspres hat aralığı, minibüs km, dolmuş hattı, rotanın binişlere bölünmesi |
| `TariffParserTests.cs` | İBB tarife PDF'lerinin okunması: taksi, İstanbulkart (aktarma, metrobüs / Marmaray / M11, vapur çiftleri, özel otobüs hatları), minibüs ve dolmuş rakamları elle kontrol edilmiş değerlerle aynı; geçerlilik tarihi; düzen değişince null; sayfadaki PDF bağlantılarının yazısından bulunması |
| `WeatherTests.cs` | Hava durumu: istenen saatin değerleri, yağış / kar / rüzgâr uyarıları, WMO kodunun Türkçesi |
| `TieTests.cs` | Eşit süreli rotalarda aynı otobüse aktarmasız binen yol ve yakın durakta bekleyen yol seçilir |
| `PointTests.cs` | Koordinat yazımları (virgül / boşluk / noktalı virgül, sonda adres), İstanbul dışı ve biçimsiz yazının reddi; Nominatim adresinden il / bölge / posta kodu / ülkenin atılması; evden ilk durağa ve son duraktan varışa yürümenin rotaya girmesi |
| `WalkingTests.cs` | Yakın durak çiftlerinin bulunması (ızgara hücre sınırında da); OpenRouteService sorgularının 3500 sınırına bölünmesi; eskimiş sürelerin en eskiden başlayarak yenilenmesi; 10 dk'yı aşan yürümenin eklenmemesi; gerçekçi olmayan OpenRouteService cevaplarının elenmesi; art arda iki yürümenin olmaması, yürü-bin-yürü'nün olması |

**Testlerin yakaladığı hata:** Arama geçmişi bozuk bir metinle okunursa sonuç sayfası çöküyordu (`SearchHistory.FromJson`). Artık boş geçmişle devam ediyor.

**Gerçek veride çapraz kontrol:** Rastgele yolculuklarda şu kurallar sınanıyor: Dijkstra'nın rotasından daha kısa tahmini süreli rota yok; BFS'in rotasından daha az duraklı rota yok; 0-1 BFS'in bulduğu aktarma sayısı, aktarma cezası çok büyük Dijkstra'nınkiyle aynı; bütün rotalar kopuksuz ve graftaki gerçek bağlantılardan oluşuyor.

## Performans ölçümleri

`CreateMyRoute.Benchmarks` programıyla ölçüldü:

```
dotnet run -c Release --project CreateMyRoute.Benchmarks
```

Gerçek graf ölçümleri, uygulamanın açılışta kurup `App_Data/graf` klasörüne yazdığı graf üzerinde yapılır; bu yüzden önce uygulama bir kez çalıştırılıp bir arama yapılmalıdır.

Her ölçüm önce ısınma için çalıştırılır, kısa işlemler en az 50 ms sürene kadar tekrarlanır, her ölçümden önce bellek temizlenir ve 7 ölçümün ortancası alınır (rota kartlarında 3). Ölçüm makinesi: 22 çekirdekli dizüstü bilgisayar, .NET 10.0.12, Release, 12 Aralık 2026. Süreler makineye ve o anki yüke göre değişir; önemli olan **büyüme oranı**: n 10 katına çıkınca süre kaç katına çıkıyor, teori ne diyor.

### Uygulamanın kendisi (Release, 12 Aralık 2026)

| Ölçüm | Süre |
|---|---|
| Açılış (çalıştırmadan "Now listening" yazısına; veriler diskte, canlı veriler arka planda) | ~5,9 sn (6 ölçüm: 5,4–7,6 sn; hızlandırmadan önce ~10,5 sn) |
| Arama, sayfanın tamamı (sefer saatleri, bekleme, trafik, A*, 8 strateji + alternatifler; `?At=…T10:00`): Kadıköy → Beşiktaş | 1,0 sn (açılıştan sonraki ilk arama 2,3 sn) |
| Taksim → Bakırköy | 0,6–0,8 sn |
| Pendik → Sarıyer (uzun yolculuk, en yavaş örnek) | 3,7–3,8 sn |

Açılışta grafın kurulması adım adım log'a yazılır (`Graf ... ms'de kuruldu: CSV ..., raylı indirme ..., İETT uygulama ...`; `StartupTimer`). Açılışı kısaltan işler:

- **Birlikte okuma:** Birbirini beklemeyen okumalar (raylı hatlar ve istasyonlar internetten, iskeleler, vapur tarifesi, tatiller, İETT, minibüs, OpenRouteService önbellekleri) en başta birlikte başlar (diskten okuyanlar `Task.Run` ile, okumanın senkron başı açılışı bekletmesin); graf yine aynı sırayla kurulur, sonuç sırayla okumakla aynı.
- **İETT geçiş saatleri:** Önce bağlantılar çıkarılır, sonra hafta içi / cumartesi / pazar tabloları paralel doldurulur; bağlantının geçişleri tabloya toplu eklenir (`Timetable.AddRange`, 6 milyon geçiş). Bu adım ~1,95 sn'den ~1 sn'ye indi.
- **Eski otobüs hatlarının silinmesi:** CSV'deki eski otobüs / metrobüs hatları listede değil kümede (`HashSet`) aranır; her durağın her bağlantısı ~800 hatlık listede tek tek aranıyordu. Graf kurulumu (13 Aralık ölçümü, veriler diskte) 6,2 sn'den 5,2 sn'ye indi (İETT uygulama 2,3 → 1,4–1,5 sn).
- **Tabloların hazırlanması:** Sefer tabloları açılışta paralel sıralanır (`Timetable.Prepare`), en kısa sefer süreleri bağlantılar için paralel hesaplanır.

Diskteki önbellekler (`App_Data`, git'e gönderilmez):

- **Okunmuş İETT verisi** (`gtfs/okunmus.json`): İETT'nin GTFS dosyaları her açılışta yeniden okunmaz; dosyalar değişmediyse ve okuma kodunun sürümü aynıysa okunmuş hâli yüklenir.
- **İETT duyuruları** (`iett-duyurular.json`): okunmuş duyurular saklanır; açılışta 300'e yakın sayfa yerine yalnızca yeni duyurular indirilir.
- **Trafik geçmişi** (`trafik-profil.json`): İBB'nin son 28 günlük saatlik indeksi günde bir kez alınır.
- **Seferlerin en kısa süresi** (`Connection.MinRideSec`): A* tahmini için her bağlantının en kısa sefer süresi açılışta bir kez hesaplanır, her aramada tarifeden yeniden aranmaz.
- Canlı veriler (İETT, Metro İstanbul, Şehir Hatları, trafik, tatiller) açılışta arka planda okunmaya başlar; ilk arama onları beklemez.

Aşağıdaki gerçek graf ölçümleri algoritmaların kendisini ölçer: sefer saatleri (bekleme) ve A* olmadan, bağlantı süreleriyle.

### Sıralama (rastgele tamsayılar)

| n | Merge sort | Quick sort | Ölçülen büyüme (merge / quick) | Teorinin beklediği (n log n) |
|---|---|---|---|---|
| 1.000 | 107 µs | 48 µs | - | - |
| 10.000 | 1,4 ms | 828 µs | ×13,5 / ×17,2 | ×13,3 |
| 100.000 | 17,7 ms | 10,4 ms | ×12,3 / ×12,6 | ×12,5 |
| 1.000.000 | 196,6 ms | 118,0 ms | ×11,1 / ×11,3 | ×12,0 |

İkisi de teoriye yakın büyüyor. 1 milyonluk liste işlemci önbelleğine sığmadığı için bu adım makinenin o anki yüküne duyarlı (önceki ölçümlerde ×21,3 / ×29,6 ve ×10,8 / ×15,5 çıkmıştı); sıçrama algoritmadan değil donanımdan. Quick sort her boyutta merge sort'tan hızlı: yerinde sıraladığı için yeni liste oluşturmuyor (ölçüme listenin kopyalanması dahil).

### Binary search (arama başına)

| n | Arama başına | Karşılaştırma sayısı (log₂ n) |
|---|---|---|
| 1.000 | 59 ns | ~10 |
| 10.000 | 80 ns | ~14 |
| 100.000 | 105 ns | ~17 |
| 1.000.000 | 144 ns | ~20 |

Liste 1000 kat büyüdü, arama süresi 2,5 kattan az arttı: O(log n).

### MyStack, MyQueue, MinHeap (n eleman ekle + hepsini çıkar, işlem başına)

| n | MyStack Push+Pop | MyQueue Enqueue+Dequeue | MinHeap Push+Pop |
|---|---|---|---|
| 1.000 | 3 ns | 6 ns | 46 ns |
| 10.000 | 3 ns | 7 ns | 89 ns |
| 100.000 | 3 ns | 12 ns | 111 ns |
| 1.000.000 | 3 ns | 30 ns | 142 ns |

- **MyStack:** İşlem başına süre n'den bağımsız: O(1). Dizi büyütmeleri seyrek olduğu için fark edilmiyor (amortize O(1)).
- **MyQueue:** İşlem sayısı O(1), ama büyük n'de yavaşlıyor: bağlı listede her eleman ayrı bir düğüm, bellekte dağınık duruyor ve bellek temizliği (GC) daha çok çalışıyor. Yavaşlık donanımdan.
- **MinHeap:** Yavaşça artıyor, O(log n) ile uyumlu. Yığın ve kuyruktan 5-50 kat yavaş: her işlemde log n kadar yer değiştirme var.

### Gerçek İstanbul grafı (12.530 durak, 114.183 bağlantı, rastgele yolculuk ortalaması)

| İşlem | Ortalama süre |
|---|---|
| Trie önek arama (`StartsWith`, 8 öneri) | 1 µs |
| BFS en az durak (`FindFewestStops`) | 14,6 ms |
| Dijkstra en hızlı (`FindFastest`) | 178,7 ms |
| Dijkstra bütün duraklara (`AllTimesFrom`) | 330,4 ms |
| 0-1 BFS en az aktarma (`FindFewestTransfers`) | 505,1 ms |
| Bütün rota kartları (`RoutePlanner.Plan`, alternatifler dahil) | 1,4 sn |
| Graf kopyası (`Clone`) | 6,4 ms |
| Kapanış uygulama (`WithClosures`: M2 + 1 istasyon) | 10,1 ms |
| Trafik uygulama (`WithTraffic`, ×1,4) | 37,7 ms |

- **BFS** sadece duraklar üzerinden gider (O(V + E)); en hızlısı o.
- **Dijkstra** (durak, hat, yürüme) durumları üzerinden gider (en fazla 63.943 durum, 2,1 milyon geçiş) ve öncelik kuyruğu yüzünden log T kadar daha yavaş; ama budama sayesinde durumların çoğuna hiç girmiyor.
- **0-1 BFS** teoride Dijkstra'dan hızlı (log T yok), ama ölçümde daha yavaş: budama yok, en az aktarmalı yolu bulana kadar aynı aktarma sayısıyla varılabilen bütün durumları geziyor. Teori sadece büyüme oranını söyler; hangi durumların gezildiği de süreyi belirler.
- **Bütün kartlar** 1,4 sn: 8 strateji paralel çalışıyor, ardından alternatifler sırayla aranıyor. Uygulamadaki arama (yukarıda) bunlara durakta beklemeyi de ekler: her binişte sefer saatine bakılır.
- Yürüme bağlantıları grafın büyük kısmı: her durak 10 dk yürüme mesafesindeki duraklara bağlı.

### Dijkstra büyüme (ızgara şeklinde yapay graflar)

Gerçek graf tek boyutta olduğu için büyümeyi görmek için yapay graflar kuruldu: her satır bir metro hattı, her sütun bir otobüs hattı.

| Durak (V) | Bağlantı (E) | Süre | Ölçülen büyüme | Teorinin beklediği (E log E) |
|---|---|---|---|---|
| 625 | 1.200 | 841 µs | - | - |
| 2.500 | 4.900 | 4,0 ms | ×4,7 | ×4,9 |
| 10.000 | 19.800 | 18,9 ms | ×4,7 | ×4,7 |
| 40.000 | 79.600 | 98,6 ms | ×5,2 | ×4,6 |

Ölçülen büyüme teorinin beklediğiyle neredeyse aynı: Dijkstra O(E log E) davranıyor.
