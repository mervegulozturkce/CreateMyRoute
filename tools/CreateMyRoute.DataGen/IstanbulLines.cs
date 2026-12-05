// ============================================================
// IstanbulLines.cs — durak ve bağlantı verisinin kaynağı (eski tools/gen.py'deki listeler)
// İçindekiler:
//   - LineSpec: bir hat — araç türü, hat adı, varsayılan durak arası süre (dk), durak listesi
//               Durak listesi "Durak|Durak:dk|..." biçiminde; ":dk" o durağa varış süresi (yoksa varsayılan)
//   - SingleSpec: tek bir bağlantı (vapur iskelesi, kısa otobüs, yürüme)
//   - Lines: bütün hatlar (raylı, metrobüs, vapur, otobüs, İBB minibüs hatları, elle eklenen dolmuşlar)
//   - Singles: tekil bağlantılar
// Yeni hat eklemek için buraya bir satır ekleyip programı çalıştır (bkz. Program.cs).
// ============================================================
namespace CreateMyRoute.DataGen
{
    public record LineSpec(string Vehicle, string Line, int DefaultMinutes, string Stops);

    public record SingleSpec(string From, string To, string Vehicle, string Line, int Minutes);

    public static class IstanbulLines
    {
        // (araç, hat, varsayılan dk, "Durak|Durak:dk|...")
        public static readonly LineSpec[] Lines =
        {
            new("Marmaray", "Marmaray", 3, "Halkalı|Mustafa Kemal|Küçükçekmece|Florya|Florya Akvaryum|Yeşilköy|Yeşilyurt|Ataköy|Bakırköy|Yenimahalle|Zeytinburnu|Kazlıçeşme|Yenikapı|Sirkeci:4|Üsküdar:4|Ayrılık Çeşmesi|Söğütlüçeşme|Feneryolu|Göztepe|Erenköy|Suadiye|Bostancı|Küçükyalı|İdealtepe|Süreyya Plajı|Maltepe|Cevizli|Atalar|Başak|Kartal|Yunus|Pendik|Kaynarca|Tersane|Güzelyalı|Aydıntepe|İçmeler|Tuzla|Çayırova|Fatih (Gebze)|Osmangazi|Darıca|Gebze"),
            new("Metro", "M1A", 2, "Yenikapı|Aksaray|Emniyet-Fatih|Topkapı|Bayrampaşa-Maltepe|Sağmalcılar|Kocatepe|Otogar|Terazidere|Davutpaşa-YTÜ|Merter|Zeytinburnu|İncirli|Bahçelievler|Şirinevler|Yenibosna|DTM-İstanbul Fuar Merkezi|Atatürk Havalimanı"),
            new("Metro", "M1B", 2, "Otogar|Esenler|Menderes|Üçyüzlü|Bağcılar Meydan|Kirazlı"),
            new("Metro", "M2", 2, "Yenikapı|Vezneciler|Haliç|Şişhane|Taksim|Osmanbey|Mecidiyeköy|Gayrettepe|Levent|4.Levent|Sanayi Mahallesi|İTÜ-Ayazağa|Atatürk Oto Sanayi|Darüşşafaka|Hacıosman:3"),
            new("Metro", "M2", 3, "Sanayi Mahallesi|Seyrantepe"),
            new("Metro", "M3", 2, "Bakırköy İDO|Özgürlük Meydanı|İncirli|Haznedar|İlkyuva|Molla Gürani|Yıldıztepe|Kirazlı|Yenimahalle (Bağcılar)|Mahmutbey|İSTOÇ|İkitelli Sanayi|Turgut Özal|Siteler|Başak Konutları|Başakşehir|Onurkent|Şehir Hastanesi|Toplu Konutlar|Kayaşehir Merkez"),
            new("Metro", "M4", 2, "Kadıköy|Ayrılık Çeşmesi|Acıbadem|Ünalan|Göztepe|Yenisahra|Kozyatağı|Bostancı|Küçükyalı|Maltepe|Huzurevi|Gülsuyu|Esenkent|Hastane-Adliye|Soğanlık|Kartal|Yakacık-Adnan Kahveci|Pendik|Tavşantepe|Fevzi Çakmak-Hastane|Yayalar-Şeyhli|Kurtköy|Sabiha Gökçen Havalimanı:3"),
            new("Metro", "M5", 2, "Üsküdar|Fıstıkağacı|Bağlarbaşı|Altunizade|Kısıklı|Bulgurlu|Ümraniye|Çarşı|Yamanevler|Çakmak|Ihlamurkuyu|Altınşehir|İmam Hatip Lisesi|Dudullu|Necip Fazıl|Çekmeköy|Meclis|Sarıgazi|Sancaktepe|Samandıra Merkez"),
            new("Metro", "M6", 2, "Levent|Nispetiye|Etiler|Boğaziçi Üniversitesi"),
            new("Metro", "M7", 2, "Mecidiyeköy|Çağlayan|Kağıthane|Nurtepe|Alibeyköy|Çırçır Mahallesi|Veysel Karani-Akşemsettin|Yeşilpınar|Kazım Karabekir|Yenimahalle (Bağcılar)|Karadeniz Mahallesi|Tekstilkent-Giyimkent|Oruç Reis|Göztepe Mahallesi|Mahmutbey"),
            new("Metro", "M8", 2, "Bostancı|Emin Ali Paşa|Ayşekadın|Kozyatağı|Küçükbakkalköy|İçerenköy|Kayışdağı|Mevlana|İMES|MODOKO|Dudullu|Huzur|Parseller"),
            new("Metro", "M11", 4, "Gayrettepe|Kağıthane|Hasdal|Kemerburgaz:5|Göktürk|İhsaniye:5|İstanbul Havalimanı:8"),
            new("Tramvay", "T1", 2, "Kabataş|Fındıklı|Tophane|Karaköy|Eminönü|Sirkeci|Gülhane|Sultanahmet|Çemberlitaş|Beyazıt|Laleli|Aksaray|Yusufpaşa|Haseki|Fındıkzade|Çapa|Pazartekke|Topkapı|Cevizlibağ|Merkezefendi|Seyitnizam|Mithatpaşa|Zeytinburnu|Mehmet Akif|Merter Tekstil Merkezi|Güngören|Akıncılar|Soğanlı|Bağcılar Meydan"),
            new("Tramvay", "T2", 3, "Taksim|Galatasaray|Tünel"),
            new("Tramvay", "T3", 3, "Kadıköy|Altıyol|Bahariye Caddesi|Moda:4"),
            new("Tramvay", "T4", 2, "Topkapı|Fetihkapı|Vatan|Edirnekapı|Şehitlik|Demirkapı|Topçular|Rami|Uluyol Bereç|Sağmalcılar|Bosna Çukurçeşme|Ali Fuat Başgil|Taşköprü|Karadeniz|Kiptaş Venezia|Cumhuriyet Mahallesi|50. Yıl-Baştabya|Hacı Şükrü|Sultançiftliği"),
            new("Tramvay", "T5", 3, "Eminönü|Küçükpazar|Cibali|Fener|Balat|Ayvansaray|Feshane|Eyüpsultan|Alibeyköy"),
            new("Füniküler", "F1", 3, "Kabataş|Taksim"),
            new("Füniküler", "F2", 2, "Karaköy|Tünel"),
            new("Teleferik", "TF1", 4, "Maçka|Taşkışla"),
            new("Teleferik", "TF2", 3, "Eyüpsultan|Piyer Loti"),
            new("Metrobüs", "34", 3, "Beylikdüzü Sondurak|Hadımköy|Cumhuriyet Mahallesi (Beylikdüzü)|Beylikdüzü Belediye|Beykent|Güzelyurt|Haramidere|Haramidere Sanayi|Saadetdere Mahallesi|Mustafa Kemal Paşa|Cihangir Üniversite Mahallesi|Avcılar Merkez|Şükrübey|İBB Sosyal Tesisler|Küçükçekmece|Cennet Mahallesi|Florya|Beşyol|Sefaköy|Yenibosna|Şirinevler|Bahçelievler|İncirli|Zeytinburnu|Merkezefendi|Cevizlibağ|Topkapı|Bayrampaşa-Maltepe|Vatan|Edirnekapı|Ayvansaray|Halıcıoğlu|Okmeydanı|Darülaceze-Perpa|Okmeydanı Hastane|Çağlayan|Mecidiyeköy|Zincirlikuyu|Burhaniye:6|Altunizade|Acıbadem|Uzunçayır|Fikirtepe|Söğütlüçeşme"),
            new("Vapur", "Adalar", 15, "Kabataş|Kınalıada:35|Burgazada|Heybeliada|Büyükada"),
            new("Otobüs", "Sahil", 5, "Kabataş|Beşiktaş:8|Ortaköy:6|Kuruçeşme:4|Arnavutköy|Bebek|Rumelihisarı|Emirgan:6|İstinye:6|Yeniköy:6|Tarabya:6|Sarıyer:10"),
            new("Otobüs", "Sahil", 5, "Üsküdar|Kuzguncuk:6|Beylerbeyi:4|Çengelköy|Kandilli|Anadolu Hisarı|Kanlıca|Çubuklu:6|Paşabahçe|Beykoz:6"),

            // ---------- Genişletme: yeni metro, vapur ve otobüs hatları ----------
            new("Metro", "M9", 2, "Ataköy|Yenibosna|Çobançeşme|29 Ekim Cumhuriyet|Doğu Sanayi|Mimar Sinan|15 Temmuz|Halkalı Caddesi|Atatürk Mahallesi|Bahariye|MASKO|İkitelli Sanayi|Ziya Gökalp Mahallesi|Olimpiyat"),
            new("Vapur", "Haliç", 5, "Üsküdar|Karaköy:15|Kasımpaşa:8|Fener:7|Hasköy:4|Balat:4|Ayvansaray|Sütlüce|Eyüpsultan"),
            new("Vapur", "Boğaz", 15, "Eminönü|Beşiktaş|Kanlıca:30|Sarıyer:20|Rumeli Kavağı:10|Anadolu Kavağı:5"),
            // Anadolu yakası
            new("Otobüs", "Bağdat Caddesi", 4, "Kadıköy|Kızıltoprak:8|Selamiçeşme:6|Caddebostan|Şaşkınbakkal|Suadiye|Bostancı:5"),
            new("Otobüs", "Fenerbahçe", 4, "Kızıltoprak|Kalamış|Fenerbahçe"),
            new("Otobüs", "Harem", 4, "Üsküdar|Salacak|Harem|Haydarpaşa:6|Kadıköy:5"),
            new("Otobüs", "Çamlıca", 6, "Bağlarbaşı|Küçük Çamlıca|Büyük Çamlıca|Kısıklı:5"),
            new("Otobüs", "Ataşehir", 6, "Kozyatağı|Ataşehir|Kayışdağı:5|Batı Ataşehir|Ümraniye:5"),
            new("Otobüs", "Kavacık", 7, "Anadolu Hisarı|Kavacık:5|Ümraniye:12"),
            new("Otobüs", "Şile", 10, "Çekmeköy|Taşdelen|Alemdağ|Ömerli:15|Şile:30"),
            new("Otobüs", "Riva", 10, "Beykoz|Anadolu Kavağı|Poyrazköy|Riva:20"),
            new("Otobüs", "Polonezköy", 25, "Beykoz|Polonezköy"),
            new("Otobüs", "Sultanbeyli", 10, "Samandıra Merkez|Sultanbeyli|Kurtköy"),
            new("Otobüs", "Tuzla", 8, "Tuzla|Aydınlı|Orhanlı"),
            // Avrupa yakası
            new("Otobüs", "Sahil Yolu", 5, "Yenikapı|Kumkapı|Samatya|Yedikule|Kazlıçeşme:4"),
            new("Otobüs", "Cerrahpaşa", 5, "Aksaray|Cerrahpaşa|Samatya"),
            new("Otobüs", "Fatih", 4, "Eminönü|Unkapanı|Saraçhane|Fatih|Edirnekapı:5"),
            new("Otobüs", "Gaziosmanpaşa", 6, "Edirnekapı|Rami|Gaziosmanpaşa|Yeşilpınar:5|Sultangazi:8|Cebeci|Habipler"),
            new("Otobüs", "Arnavutköy", 10, "Habipler|Bolluca|Arnavutköy Merkez|İstanbul Havalimanı:20"),
            new("Otobüs", "Kurtuluş", 5, "Taksim|Kurtuluş|Feriköy|Osmanbey"),
            new("Otobüs", "Yıldız", 4, "Beşiktaş|Yıldız|Balmumcu|Zincirlikuyu"),
            new("Otobüs", "Etiler", 10, "Bebek|Etiler"),
            new("Otobüs", "Maslak", 5, "4.Levent|Maslak|Darüşşafaka:6"),
            new("Otobüs", "Gültepe", 5, "Kağıthane|Gültepe|Çeliktepe|Levent"),
            new("Otobüs", "Kilyos", 10, "Sarıyer|Zekeriyaköy:15|Kilyos"),
            new("Otobüs", "Garipçe", 10, "Sarıyer|Rumeli Kavağı|Garipçe:12"),
            new("Otobüs", "Belgrad Ormanı", 10, "Sarıyer|Bahçeköy|Kemerburgaz:12"),
            new("Otobüs", "Esenler", 6, "Esenler|Atışalanı|Güngören"),
            new("Otobüs", "Kocasinan", 6, "Bahçelievler|Kocasinan|Bağcılar Meydan"),
            new("Otobüs", "Güneşli", 7, "Bağcılar Meydan|Güneşli|Mahmutbey"),
            new("Otobüs", "Esenyurt", 8, "Haramidere|Esenyurt Meydan|Kıraç:10"),
            new("Otobüs", "Ambarlı", 6, "Avcılar Merkez|Ambarlı|Beylikdüzü Belediye:8"),
            new("Otobüs", "Gürpınar", 6, "Beylikdüzü Belediye|Yakuplu|Gürpınar"),
            new("Otobüs", "Silivri", 12, "Beylikdüzü Sondurak|Mimarsinan (Büyükçekmece)|Büyükçekmece:8|Selimpaşa:15|Silivri:15"),
            new("Otobüs", "Çatalca", 25, "Büyükçekmece|Çatalca"),

            // ---------- Genişletme 2: semt içi otobüs hatları (metro / Marmaray olmayan mahalleler) ----------
            // Anadolu yakası
            new("Otobüs", "Aydos", 8, "Sultanbeyli|Aydos Ormanı:10|Yakacık-Adnan Kahveci:12"),
            new("Otobüs", "Paşaköy", 8, "Sultanbeyli|Paşaköy"),
            new("Otobüs", "Uğurmumcu", 5, "Kartal|Uğurmumcu|Yakacık-Adnan Kahveci:6"),
            new("Otobüs", "Başıbüyük", 7, "Maltepe|Başıbüyük:8|Esenkent:6"),
            new("Otobüs", "Yenişehir", 8, "Pendik|Yenişehir:10|Kurtköy"),
            new("Otobüs", "Koşuyolu", 5, "Kadıköy|Hasanpaşa|Koşuyolu|Acıbadem:4"),
            new("Otobüs", "Ferhatpaşa", 5, "Ataşehir|Barbaros:4|Ferhatpaşa|Kayışdağı"),
            new("Otobüs", "Şerifali", 6, "Ümraniye|Tepeüstü|Şerifali|Dudullu:5"),
            new("Otobüs", "Taşdelen", 8, "Sarıgazi|Taşdelen"),
            new("Otobüs", "Acarkent", 9, "Beykoz|Acarkent:10|Kavacık:8"),
            new("Otobüs", "Burhaniye", 6, "Beylerbeyi|Burhaniye|Altunizade:5"),
            // Avrupa yakası
            new("Otobüs", "Bahçeşehir", 12, "Kayaşehir Merkez|Bahçeşehir|Esenyurt Meydan:15"),
            new("Otobüs", "Atakent", 6, "Halkalı|Atakent:5|İkitelli Sanayi:10"),
            new("Otobüs", "Kanarya", 5, "Küçükçekmece|Kanarya|Sefaköy:6"),
            new("Otobüs", "İslambey", 4, "Eyüpsultan|İslambey|Silahtarağa|Alibeyköy"),
            new("Otobüs", "Talatpaşa", 4, "Gültepe|Talatpaşa|Okmeydanı:5"),
            new("Otobüs", "Gürsel", 5, "Kağıthane|Gürsel:4|Seyrantepe:6"),
            new("Otobüs", "Fulya", 5, "Mecidiyeköy|Fulya|Balmumcu"),
            new("Otobüs", "Ulus", 7, "Ortaköy|Ulus:8|Etiler:6"),
            new("Otobüs", "Akatlar", 5, "Levent|Akatlar|Etiler:4"),
            new("Otobüs", "Tarlabaşı", 5, "Taksim|Tarlabaşı:4|Kasımpaşa:8"),
            new("Otobüs", "Küçükköy", 6, "Gaziosmanpaşa|Küçükköy|Cebeci"),
            new("Otobüs", "Gazi", 8, "Sultangazi|Gazi Mahallesi"),
            new("Otobüs", "Beştelsiz", 5, "Zeytinburnu|Beştelsiz|Seyitnizam"),
            new("Otobüs", "Siyavuşpaşa", 5, "Şirinevler|Siyavuşpaşa"),

            // ---------- Genişletme 3: ilçe ilçe mahalle hatları ----------
            // Uçlar mevcut raylı / metrobüs duraklarına bağlanır. Süreler yaklaşıktır.
            // Aynı adlı mahalleler parantezle ayrılır: "Yalı (Kartal)", "Yalı (Maltepe)".
            // Arnavutköy
            new("Otobüs", "Arnavutköy 1", 6, "Arnavutköy Merkez|Taşoluk|Haraççı|Hadımköy:8"),
            new("Otobüs", "Arnavutköy 2", 7, "Arnavutköy Merkez|Boyalık|Baklalı|Durusu:12|Karaburun:12"),
            new("Otobüs", "Arnavutköy 3", 7, "İstanbul Havalimanı|Tayakadın:8|Yeniköy (Arnavutköy)|Sazlıbosna|Dursunköy|Arnavutköy Merkez"),
            new("Otobüs", "Arnavutköy 4", 6, "Bolluca|Yeşilbayır|Hastane (Arnavutköy)|Arnavutköy Merkez"),
            // Ataşehir
            new("Otobüs", "Ataşehir 1", 4, "Ataşehir|Atatürk (Ataşehir)|Aşık Veysel|Esatpaşa|Kayışdağı"),
            new("Otobüs", "Ataşehir 2", 4, "Batı Ataşehir|Fetih (Ataşehir)|İnönü (Ataşehir)|Yeni Çamlıca|Örnek|Ümraniye"),
            // Avcılar
            new("Otobüs", "Avcılar 1", 4, "Avcılar Merkez|Denizköşkler|Gümüşpala|Firuzköy|Üniversite (Avcılar)|Ambarlı"),
            new("Otobüs", "Avcılar 2", 4, "Avcılar Merkez|Tahtakale (Avcılar)|Yeşilkent|Saadetdere Mahallesi"),
            // Bağcılar
            new("Otobüs", "Bağcılar 1", 4, "Bağcılar Meydan|Kemalpaşa|Yavuzselim|Hürriyet (Bağcılar)|Güneşli"),
            new("Otobüs", "Bağcılar 2", 4, "Kirazlı|Bağlar|Çınar (Bağcılar)|Evren|Yenigün|Mahmutbey"),
            new("Otobüs", "Bağcılar 3", 4, "Bağcılar Meydan|Fevzi Çakmak (Bağcılar)|100. Yıl|Demirkapı"),
            // Bahçelievler
            new("Otobüs", "Bahçelievler", 4, "Bahçelievler|Zafer (Bahçelievler)|Cumhuriyet (Bahçelievler)|Hürriyet (Bahçelievler)|Yenibosna"),
            // Bakırköy
            new("Otobüs", "Bakırköy 1", 4, "Bakırköy|Zuhuratbaba|Cevizlik|Kartaltepe|Osmaniye|Merter"),
            new("Otobüs", "Bakırköy 2", 4, "Bakırköy|Sakızağacı|Zeytinlik|Şenlikköy|Basınköy|Florya"),
            // Başakşehir
            new("Otobüs", "Başakşehir 1", 5, "Başakşehir|Altınşehir (Başakşehir)|Güvercintepe|Şahintepe|Kayabaşı|Kayaşehir Merkez"),
            new("Otobüs", "Başakşehir 2", 8, "Kayaşehir Merkez|Şamlar"),
            // Bayrampaşa
            new("Otobüs", "Bayrampaşa 1", 4, "Bayrampaşa-Maltepe|Yıldırım|Muratpaşa|İsmetpaşa|Kocatepe"),
            new("Otobüs", "Bayrampaşa 2", 4, "Sağmalcılar|Altıntepsi|Cevatpaşa|Yenidoğan (Bayrampaşa)|Terazidere"),
            // Beşiktaş
            new("Otobüs", "Beşiktaş 1", 3, "Beşiktaş|Sinanpaşa|Cihannüma|Türkali|Vişnezade|Dikilitaş|Balmumcu"),
            new("Otobüs", "Beşiktaş 2", 3, "Beşiktaş|Abbasağa|Mecidiye|Muradiye|Yıldız"),
            new("Otobüs", "Beşiktaş 3", 4, "Gayrettepe|Levazım|Kültür|Ulus"),
            new("Otobüs", "Beşiktaş 4", 4, "4.Levent|Konaklar"),
            // Beykoz
            new("Otobüs", "Beykoz 1", 5, "Beykoz|Yalıköy|Ortaçeşme|Soğuksu|Akbaba:8|Göllü:8|Polonezköy:10"),
            new("Otobüs", "Beykoz 2", 4, "Kavacık|Rüzgarlıbahçe|Çiğdem|İncirköy|Çubuklu"),
            new("Otobüs", "Beykoz 3", 5, "Paşabahçe|Çengeldere|Tokatköy|Alibahadır:8|Paşamandıra:8|Riva:15"),
            new("Otobüs", "Beykoz 4", 4, "Kavacık|Göksu|Anadolu Hisarı"),
            // Beylikdüzü
            new("Otobüs", "Beylikdüzü 1", 4, "Beylikdüzü Belediye|Barış|Büyükşehir|Kavaklı|Dereağzı|Beylikdüzü Sondurak"),
            new("Otobüs", "Beylikdüzü 2", 4, "Beylikdüzü Belediye|Marmara (Beylikdüzü)|Sahil (Beylikdüzü)|Adnan Kahveci (Beylikdüzü)|Yakuplu"),
            // Beyoğlu
            new("Otobüs", "Beyoğlu 1", 4, "Taksim|Gümüşsuyu|Firuzağa|Kılıçali Paşa|Tophane"),
            new("Otobüs", "Beyoğlu 2", 3, "Şişhane|Asmalımescit|Tomtom|Galatasaray"),
            new("Otobüs", "Beyoğlu 3", 4, "Taksim|Dolapdere|Hacıahmet|Piyalepaşa|Okmeydanı"),
            new("Otobüs", "Beyoğlu 4", 4, "Kasımpaşa|Kulaksız|Kaptanpaşa|Fetihtepe|Örnektepe|Sütlüce"),
            new("Otobüs", "Beyoğlu 5", 3, "Taksim|Kalyoncu Kulluğu|Tarlabaşı"),
            // Büyükçekmece
            new("Otobüs", "Büyükçekmece 1", 5, "Büyükçekmece|Dizdariye|Pınartepe|Batıköy|Kumburgaz:6|Selimpaşa:8"),
            new("Otobüs", "Büyükçekmece 2", 6, "Büyükçekmece|Alkent 2000|Türkoba|Muratbey|Karaağaç"),
            new("Otobüs", "Büyükçekmece 3", 5, "Kumburgaz|Kamiloba|Sinanoba"),
            // Çatalca
            new("Otobüs", "Çatalca 1", 10, "Çatalca|Ovayenice:8|Subaşı"),
            new("Otobüs", "Çatalca 2", 10, "Çatalca|Gökçeali|İnceğiz"),
            // Çekmeköy
            new("Otobüs", "Çekmeköy 1", 4, "Çekmeköy|Hamidiye (Çekmeköy)|Nişantepe|Çatalmeşe|Alemdağ"),
            new("Otobüs", "Çekmeköy 2", 4, "Çekmeköy|Ekşioğlu|Hüseyinli|Kirazlıdere|Taşdelen"),
            new("Otobüs", "Çekmeköy 3", 8, "Alemdağ|Reşadiye|Sırapınar|Ömerli"),
            new("Otobüs", "Çekmeköy 4", 4, "Taşdelen|Soğukpınar|Çamlık (Çekmeköy)|Aydınlar|Çekmeköy"),
            // Esenler
            new("Otobüs", "Esenler 1", 4, "Esenler|Tuna|Turgutreis (Esenler)|Nine Hatun|Havaalanı (Esenler)|Atışalanı"),
            new("Otobüs", "Esenler 2", 4, "Menderes|Birlik|Namık Kemal (Esenler)|Kemer (Esenler)|Davutpaşa-YTÜ"),
            // Esenyurt
            new("Otobüs", "Esenyurt 1", 4, "Esenyurt Meydan|İncirtepe|Battalgazi|Orhan Gazi|Selahaddin Eyyubi|Kıraç"),
            new("Otobüs", "Esenyurt 2", 4, "Esenyurt Meydan|Akevler|Ardıçlı|Gökevler|Yenikent|Bahçeşehir"),
            new("Otobüs", "Esenyurt 3", 4, "Haramidere|Bağlarçeşme|Balıkyolu|Koza|Pınar (Esenyurt)|Esenyurt Meydan"),
            new("Otobüs", "Esenyurt 4", 4, "Esenyurt Meydan|Mehterçeşme|Piri Reis|Sultaniye|Üçevler|Akçaburgaz|Kıraç"),
            // Eyüpsultan
            new("Otobüs", "Eyüpsultan 1", 4, "Eyüpsultan|Defterdar|Nişancı|Düğmeciler|Rami"),
            new("Otobüs", "Eyüpsultan 2", 4, "Alibeyköy|Karadolap|Güzeltepe|Akpınar (Eyüpsultan)|Göktürk:8"),
            new("Otobüs", "Eyüpsultan 3", 4, "Alibeyköy|Emniyettepe|Yeşilpınar"),
            new("Otobüs", "Eyüpsultan 4", 8, "Kemerburgaz|Odayeri|Ağaçlı:10"),
            new("Otobüs", "Eyüpsultan 5", 6, "Göktürk|Pirinççi|Işıklar|Kemerburgaz"),
            new("Otobüs", "Eyüpsultan 6", 4, "Rami|Sakarya (Eyüpsultan)|Topçular"),
            // Fatih
            new("Otobüs", "Fatih 1", 3, "Eminönü|Tahtakale|Süleymaniye|Mercan|Beyazıt"),
            new("Otobüs", "Fatih 2", 3, "Unkapanı|Zeyrek|Atikali|Çarşamba|Fener"),
            new("Otobüs", "Fatih 3", 3, "Fatih|Karagümrük|Draman|Edirnekapı"),
            new("Otobüs", "Fatih 4", 3, "Fatih|Hırka-i Şerif|Seyyid Ömer|Fındıkzade"),
            new("Otobüs", "Fatih 5", 3, "Sultanahmet|Cankurtaran|Küçük Ayasofya|Kadırga|Kumkapı"),
            new("Otobüs", "Fatih 6", 3, "Çemberlitaş|Binbirdirek|Küçük Ayasofya"),
            new("Otobüs", "Fatih 7", 4, "Cerrahpaşa|Kocamustafapaşa|Silivrikapı|Mevlanakapı|Topkapı"),
            new("Otobüs", "Fatih 8", 3, "Pazartekke|Şehremini|Silivrikapı"),
            // Gaziosmanpaşa
            new("Otobüs", "Gaziosmanpaşa 1", 4, "Gaziosmanpaşa|Pazariçi|Şemsipaşa|Yıldıztabya|Karlıtepe|Küçükköy"),
            new("Otobüs", "Gaziosmanpaşa 2", 4, "Gaziosmanpaşa|Sarıgöl|Karayolları|Karadeniz Mahallesi"),
            // Güngören
            new("Otobüs", "Güngören 1", 4, "Güngören|Gençosman|Mareşal Çakmak|Güneştepe|Güven|Tozkoparan|Merter"),
            new("Otobüs", "Güngören 2", 4, "Haznedar|Mehmet Nesih Özmen|Güngören"),
            // Kadıköy
            new("Otobüs", "Kadıköy 1", 3, "Kadıköy|Osmanağa|Rasimpaşa|Yeldeğirmeni|Haydarpaşa"),
            new("Otobüs", "Kadıköy 2", 4, "Kızıltoprak|Zühtüpaşa|Söğütlüçeşme"),
            new("Otobüs", "Kadıköy 3", 4, "Göztepe|Merdivenköy|Sahrayıcedit|Kozyatağı"),
            new("Otobüs", "Kadıköy 4", 4, "Fikirtepe|Dumlupınar|Eğitim|Hasanpaşa"),
            // Kağıthane
            new("Otobüs", "Kağıthane 1", 4, "Kağıthane|Hamidiye (Kağıthane)|Yahya Kemal|Telsizler|Şirintepe|Nurtepe"),
            new("Otobüs", "Kağıthane 2", 4, "Gültepe|Ortabayır|Harmantepe|Emniyetevleri|Seyrantepe"),
            new("Otobüs", "Kağıthane 3", 4, "Çağlayan|Yeşilce|Sultan Selim|Seyrantepe"),
            // Kartal
            new("Otobüs", "Kartal 1", 4, "Kartal|Kordonboyu|Yalı (Kartal)|Orhantepe|Cevizli"),
            new("Otobüs", "Kartal 2", 4, "Kartal|Topselvi|Çavuşoğlu|Petrol İş|Esentepe (Kartal)|Uğurmumcu"),
            new("Otobüs", "Kartal 3", 4, "Yakacık-Adnan Kahveci|Gümüşpınar|Karlıktepe|Soğanlık"),
            // Küçükçekmece
            new("Otobüs", "Küçükçekmece 1", 4, "Küçükçekmece|İnönü (Küçükçekmece)|Tevfikbey|Sefaköy"),
            new("Otobüs", "Küçükçekmece 2", 5, "Halkalı|Sultanmurat|Yeşilova|Yarımburgaz:8"),
            // Maltepe
            new("Otobüs", "Maltepe 1", 4, "Maltepe|Feyzullah|Altayçeşme|Girne|Altıntepe|Küçükyalı"),
            new("Otobüs", "Maltepe 2", 5, "Maltepe|Yalı (Maltepe)|Büyükbakkalköy:6|Zümrütevler|Gülsuyu"),
            new("Otobüs", "Maltepe 3", 4, "Küçükyalı|Aydınevler|Büyükbakkalköy"),
            new("Otobüs", "Maltepe 4", 4, "Gülsuyu|Gülensu|Başıbüyük"),
            // Pendik
            new("Otobüs", "Pendik 1", 4, "Pendik|Ramazanoğlu|Yeşilbağlar|Velibaba|Dolayoba|Fevzi Çakmak-Hastane"),
            new("Otobüs", "Pendik 2", 4, "Pendik|Çamçeşme|Esenyalı|Güzelyalı"),
            new("Otobüs", "Pendik 3", 4, "Kurtköy|Ahmet Yesevi|Sülüntepe|Sapanbağları|Çınardere|Pendik"),
            new("Otobüs", "Pendik 4", 5, "Kurtköy|Harmandere|Kavakpınar|Güllübağlar|Kaynarca"),
            // Sancaktepe
            new("Otobüs", "Sancaktepe 1", 4, "Sancaktepe|Hilal|Kemal Türkler|Merve|Yenidoğan (Sancaktepe)|Sarıgazi"),
            new("Otobüs", "Sancaktepe 2", 4, "Samandıra Merkez|Emek (Sancaktepe)|Safa|Yunus Emre (Sancaktepe)|Sancaktepe"),
            // Sarıyer
            new("Otobüs", "Sarıyer 1", 4, "Tarabya|Kireçburnu|Büyükdere|Sarıyer"),
            new("Otobüs", "Sarıyer 2", 5, "İstinye|Reşitpaşa|Çamlıtepe|Pınar (Sarıyer)|Maslak"),
            new("Otobüs", "Sarıyer 3", 4, "Emirgan|Baltalimanı|Rumelihisarı"),
            new("Otobüs", "Sarıyer 4", 5, "İTÜ-Ayazağa|Ayazağa|PTT Evleri|Ferahevler|Maden (Sarıyer)|Sarıyer"),
            new("Otobüs", "Sarıyer 5", 6, "Sarıyer|Kocataş|Gümüşdere:10|Kilyos"),
            new("Otobüs", "Sarıyer 6", 8, "Rumeli Kavağı|Rumelifeneri|Garipçe"),
            new("Otobüs", "Sarıyer 7", 7, "Zekeriyaköy|Uskumruköy|Demirciköy|Kilyos"),
            new("Otobüs", "Sarıyer 8", 4, "Maslak|Poligon|İstinye"),
            // Silivri
            new("Otobüs", "Silivri 1", 5, "Silivri|Alibey (Silivri)|Alipaşa|Piri Mehmet Paşa|Semizkumlar|Selimpaşa"),
            new("Otobüs", "Silivri 2", 12, "Silivri|Gümüşyaka"),
            new("Otobüs", "Silivri 3", 12, "Silivri|Değirmenköy:15|Kınalı|Çanta"),
            new("Otobüs", "Silivri 4", 6, "Silivri|Gazitepe"),
            // Sultanbeyli
            new("Otobüs", "Sultanbeyli 1", 4, "Sultanbeyli|Abdurrahmangazi|Adil|Mehmet Akif (Sultanbeyli)|Hasanpaşa (Sultanbeyli)|Aydos Ormanı:8"),
            new("Otobüs", "Sultanbeyli 2", 4, "Sultanbeyli|Mecidiye (Sultanbeyli)|Orhangazi (Sultanbeyli)|Turgut Reis (Sultanbeyli)|Kurtköy:8"),
            // Sultangazi
            new("Otobüs", "Sultangazi 1", 4, "Sultangazi|75. Yıl|Malkoçoğlu|Zübeyde Hanım|Habipler"),
            new("Otobüs", "Sultangazi 2", 4, "Sultangazi|Yayla (Sultangazi)|Eski Habipler|Gazi Mahallesi"),
            // Şile
            new("Otobüs", "Şile 1", 8, "Şile|Kumbaba"),
            new("Otobüs", "Şile 2", 40, "Şile|Ağva"),
            // Şişli
            new("Otobüs", "Şişli 1", 3, "Osmanbey|Halaskargazi|Bomonti|Feriköy"),
            new("Otobüs", "Şişli 2", 4, "Mecidiyeköy|Esentepe|Gayrettepe"),
            new("Otobüs", "Şişli 3", 4, "Mecidiyeköy|Kuştepe|Mahmut Şevket Paşa|Okmeydanı"),
            new("Otobüs", "Şişli 4", 4, "Mecidiyeköy|Gülbahar|Eskişehir|Teşvikiye|Nişantaşı"),
            new("Otobüs", "Şişli 5", 3, "Feriköy|Ergenekon|Duatepe|Bozkurt|Kurtuluş"),
            new("Otobüs", "Şişli 6", 4, "Çağlayan|Halide Edip Adıvar|İzzetpaşa|Mecidiyeköy"),
            new("Otobüs", "Şişli 7", 3, "Harbiye|Pangaltı|Osmanbey"),
            // Tuzla
            new("Otobüs", "Tuzla 1", 4, "Tuzla|Postane|Evliya Çelebi (Tuzla)|Mescit|Şifa|İçmeler"),
            new("Otobüs", "Tuzla 2", 8, "Orhanlı|Akfırat|Tepeören"),
            // Ümraniye
            new("Otobüs", "Ümraniye 1", 4, "Ümraniye|Atakent (Ümraniye)|Esenşehir|Esenevler|Tatlısu|Necip Fazıl"),
            new("Otobüs", "Ümraniye 2", 4, "Çarşı|Adem Yavuz|Armağanevler|Cemil Meriç|Dudullu"),
            new("Otobüs", "Ümraniye 3", 4, "Bulgurlu|Elmalıkent|İnkılap|Hekimbaşı|Ümraniye"),
            new("Otobüs", "Ümraniye 4", 4, "Yamanevler|Madenler|Saray (Ümraniye)|Site (Ümraniye)|Tantavi|Topağacı|Çakmak"),
            // Üsküdar
            new("Otobüs", "Üsküdar 1", 3, "Üsküdar|Ahmediye|Selamiali|Zeynep Kamil|Murat Reis|Bağlarbaşı"),
            new("Otobüs", "Üsküdar 2", 3, "Üsküdar|Doğancılar|Selimiye|Harem"),
            new("Otobüs", "Üsküdar 3", 4, "Kuzguncuk|Sultantepe|İcadiye|Bağlarbaşı"),
            new("Otobüs", "Üsküdar 4", 4, "Beylerbeyi|Küplüce|Kirazlıtepe|Ferah|Büyük Çamlıca"),
            new("Otobüs", "Üsküdar 5", 4, "Çengelköy|Kuleli|Kandilli|Küçüksu|Anadolu Hisarı"),
            new("Otobüs", "Üsküdar 6", 4, "Ünalan|Yavuz Türk|Bulgurlu"),
            // Zeytinburnu
            new("Otobüs", "Zeytinburnu 1", 4, "Zeytinburnu|Sümer|Nuripaşa|Gökalp|Merkezefendi"),
            new("Otobüs", "Zeytinburnu 2", 4, "Kazlıçeşme|Telsiz|Yeşiltepe|Çırpıcı|Veliefendi|Merter"),
            // Adalar
            new("Otobüs", "Büyükada", 6, "Büyükada|Maden (Büyükada)|Nizam"),
            // Kadıköy (devam)
            new("Otobüs", "Kadıköy 5", 3, "Kadıköy|Kuşdili|Caferağa|Moda"),
            new("Otobüs", "Kadıköy 6", 4, "Suadiye|Çiftehavuzlar|Caddebostan"),
            // Bahçelievler (devam)
            new("Otobüs", "Bahçelievler 2", 4, "Bahçelievler|Fevzi Çakmak (Bahçelievler)|Siyavuşpaşa"),
            // Küçükçekmece (devam)
            new("Otobüs", "Küçükçekmece 3", 4, "Sefaköy|Atatürk (Küçükçekmece)|Fatih (Küçükçekmece)|Cumhuriyet (Küçükçekmece)|Halkalı"),
            new("Otobüs", "Küçükçekmece 4", 4, "Küçükçekmece|Gültepe (Küçükçekmece)|Söğütlüçeşme (Küçükçekmece)|Kartaltepe (Küçükçekmece)|Sefaköy"),
            new("Otobüs", "Küçükçekmece 5", 4, "Halkalı|Mehmet Akif (Küçükçekmece)|İstasyon (Küçükçekmece)|Kemalpaşa (Küçükçekmece)|Atakent"),
            // Bağcılar (devam)
            new("Otobüs", "Bağcılar 4", 4, "Bağcılar Meydan|Merkez (Bağcılar)|Sancaktepe (Bağcılar)|Göztepe Mahallesi"),
            new("Otobüs", "Bağcılar 5", 4, "Güneşli|Barbaros (Bağcılar)|İnönü (Bağcılar)|Kirazlı"),
            // Esenyurt (devam)
            new("Otobüs", "Esenyurt 5", 4, "Esenyurt Meydan|Cumhuriyet (Esenyurt)|Atatürk (Esenyurt)|Fatih (Esenyurt)|İnönü (Esenyurt)|Saadetdere Mahallesi"),
            new("Otobüs", "Esenyurt 6", 4, "Kıraç|Yunus Emre (Esenyurt)|Zafer (Esenyurt)|Namık Kemal (Esenyurt)|Mevlana (Esenyurt)|Esenyurt Meydan"),
            new("Otobüs", "Esenyurt 7", 4, "Esenyurt Meydan|Aşık Veysel (Esenyurt)|Akşemsettin (Esenyurt)|Şehitler|Barbaros Hayrettin Paşa (Esenyurt)|İstiklal (Esenyurt)"),
            // Ataşehir (devam)
            new("Otobüs", "Ataşehir 3", 4, "Ataşehir|Mimar Sinan (Ataşehir)|Mustafa Kemal (Ataşehir)|Yenişehir (Ataşehir)|Kozyatağı"),
            // Tuzla (devam)
            new("Otobüs", "Tuzla 3", 4, "Tuzla|Cami (Tuzla)|Fatih (Tuzla)|Mimar Sinan (Tuzla)|Yayla (Tuzla)|Aydınlı"),
            new("Otobüs", "Tuzla 4", 4, "İçmeler|İstasyon (Tuzla)|Orta (Tuzla)"),
            // Pendik (devam)
            new("Otobüs", "Pendik 5", 4, "Pendik|Batı (Pendik)|Doğu (Pendik)|Orta (Pendik)|Kaynarca"),
            new("Otobüs", "Pendik 6", 4, "Pendik|Bahçelievler (Pendik)|Dumlupınar (Pendik)|Orhangazi (Pendik)|Yenişehir"),
            // Kartal (devam)
            new("Otobüs", "Kartal 4", 4, "Kartal|Cumhuriyet (Kartal)|Hürriyet (Kartal)|Yukarı (Kartal)|Ortamahalle (Kartal)|Yakacık-Adnan Kahveci"),
            new("Otobüs", "Kartal 5", 3, "Yakacık-Adnan Kahveci|Yakacık Çarşı|Yakacık Yeni"),
            // Maltepe (devam)
            new("Otobüs", "Maltepe 5", 4, "Maltepe|Bağlarbaşı (Maltepe)|Fındıklı (Maltepe)|Çınar (Maltepe)|Başıbüyük"),
            // Ümraniye (devam)
            new("Otobüs", "Ümraniye 5", 4, "Ümraniye|İstiklal (Ümraniye)|Namık Kemal (Ümraniye)|Kazım Karabekir (Ümraniye)|Mehmet Akif (Ümraniye)|Yukarı Dudullu|Dudullu"),
            new("Otobüs", "Ümraniye 6", 4, "Necip Fazıl|Aşağı Dudullu|Yeni Sanayi (Ümraniye)"),
            // Gaziosmanpaşa (devam)
            new("Otobüs", "Gaziosmanpaşa 3", 4, "Gaziosmanpaşa|Merkez (Gaziosmanpaşa)|Yenimahalle (Gaziosmanpaşa)|Bağlarbaşı (Gaziosmanpaşa)|Mevlana (Gaziosmanpaşa)|Hürriyet (Gaziosmanpaşa)|Fevzi Çakmak (Gaziosmanpaşa)|Karadeniz Mahallesi"),
            // Minibüs hatları. Kaynak: İBB Açık Veri Portalı, "Minibüs Hatları Verisi" (Kasım 2026).
            // Hat numarası ve geçtiği yerler gerçek; süre tahmini: güzergâh uzunluğu (km) x 3 dk, duraklara eşit bölündü.
            // Hat adında geçen ama listemizde olmayan mahalleler atlandı; aynı adlı başka semtler elle düzeltildi.
            // Anadolu yakası
            new("Minibüs", "BL400", 10, "Sultanbeyli|Aydos Ormanı|Kurtköy"),
            new("Minibüs", "BL401", 22, "Sultanbeyli|Sarıgazi|Dudullu"),
            new("Minibüs", "C115", 16, "Üsküdar|Çengelköy|Ümraniye"),
            new("Minibüs", "C116", 15, "Uzunçayır|Ataşehir|Ferhatpaşa"),
            new("Minibüs", "C117", 8, "Üsküdar|Koşuyolu|Acıbadem"),
            new("Minibüs", "C127", 19, "Kartal|Soğanlık|Yakacık-Adnan Kahveci|Samandıra Merkez"),
            new("Minibüs", "C308", 23, "Küçükyalı|Aydınevler|Fındıklı (Maltepe)"),
            new("Minibüs", "C310", 37, "Pendik|Aydos Ormanı"),
            new("Minibüs", "C311", 9, "Dudullu|Esenşehir|Sarıgazi|Taşdelen|Abdurrahmangazi"),
            new("Minibüs", "C312", 32, "Ümraniye|Hekimbaşı"),
            new("Minibüs", "C314", 33, "Ümraniye|Dumlupınar"),
            new("Minibüs", "C319", 86, "Küçükyalı|Gebze"),
            new("Minibüs", "C367", 9, "Beykoz|Hekimbaşı|Paşabahçe|Rüzgarlıbahçe"),
            new("Minibüs", "C50", 78, "Kadıköy|Pendik"),
            new("Minibüs", "C51", 56, "Aydınevler|Yakacık-Adnan Kahveci"),
            new("Minibüs", "C55", 29, "Kadıköy|Yenisahra|Batı Ataşehir"),
            new("Minibüs", "C56", 13, "Üsküdar|Ümraniye|Reşadiye"),
            new("Minibüs", "C57", 19, "Kadıköy|Koşuyolu|Ümraniye"),
            new("Minibüs", "C58", 13, "Maltepe|Gülsuyu|Gülensu"),
            new("Minibüs", "C64", 38, "Maltepe|Başıbüyük"),
            new("Minibüs", "C65", 39, "Kadıköy|Ümraniye"),
            new("Minibüs", "C70", 55, "Bostancı|Dudullu"),
            new("Minibüs", "C71", 28, "Kadıköy|Acıbadem"),
            new("Minibüs", "C72", 85, "Pendik|Tuzla"),
            new("Minibüs", "C76", 45, "Kadıköy|Çengelköy"),
            new("Minibüs", "C77", 23, "Ümraniye|Dudullu|Çekmeköy"),
            new("Minibüs", "C78", 17, "Kartal|Topselvi|Sapanbağları"),
            new("Minibüs", "C81", 12, "Kartal|Esentepe (Kartal)|Soğanlık|Gümüşpınar"),
            new("Minibüs", "C82", 19, "Pendik|Topselvi"),
            new("Minibüs", "C86", 79, "Kartal|Samandıra Merkez"),
            new("Minibüs", "C87", 21, "Maltepe|Esenkent"),
            new("Minibüs", "C88", 22, "Pendik|Kurtköy|Harmandere|Orhanlı"),
            new("Minibüs", "C89", 32, "Pendik|Kaynarca"),
            new("Minibüs", "C90", 40, "Kartal|Esenkent"),
            new("Minibüs", "C91", 19, "Maltepe|Zümrütevler"),
            new("Minibüs", "ŞL03", 39, "Şile|Kumbaba"),
            new("Minibüs", "ŞL18", 142, "Şile|Ağva"),
            // Avrupa yakası
            new("Minibüs", "A01", 4, "Bakırköy|Merter|Davutpaşa-YTÜ"),
            new("Minibüs", "A02", 20, "Yenibosna|Şirinevler"),
            new("Minibüs", "A03", 10, "Bakırköy|Bağcılar Meydan|Şirinevler"),
            new("Minibüs", "A07", 31, "Şirinevler|Yenibosna"),
            new("Minibüs", "A08", 16, "Küçükçekmece|Sefaköy"),
            new("Minibüs", "A10", 11, "Yenimahalle (Bağcılar)|Merter|Topkapı"),
            new("Minibüs", "A11", 11, "Cevatpaşa|Otogar|Eyüpsultan|Edirnekapı"),
            new("Minibüs", "A16", 12, "Gazi Mahallesi|Cebeci|Küçükköy|Edirnekapı"),
            new("Minibüs", "A17", 14, "Eyüpsultan|Gaziosmanpaşa|Bayrampaşa-Maltepe"),
            new("Minibüs", "A18", 18, "Bakırköy|Şirinevler|Güneşli|Mahmutbey"),
            new("Minibüs", "A19", 13, "Bakırköy|Esenler|Atışalanı|Otogar"),
            new("Minibüs", "A208", 68, "Şirinevler|Atakent"),
            new("Minibüs", "A213", 27, "Küçükçekmece|Sefaköy"),
            new("Minibüs", "A215", 53, "Sefaköy|Mehmet Akif (Küçükçekmece)"),
            new("Minibüs", "A216", 85, "Sefaköy|Kayabaşı"),
            new("Minibüs", "A239", 34, "Küçükçekmece|Avcılar Merkez"),
            new("Minibüs", "A24", 15, "Atışalanı|Esenler|Topkapı"),
            new("Minibüs", "A26", 50, "Bağcılar Meydan|Topkapı"),
            new("Minibüs", "A27", 12, "Yıldıztabya|Pazariçi|Topkapı"),
            new("Minibüs", "A29", 26, "İncirli|Bağcılar Meydan|Mahmutbey"),
            new("Minibüs", "A30", 35, "Topkapı|İSTOÇ"),
            new("Minibüs", "A31", 22, "Bakırköy|İkitelli Sanayi|Mahmutbey"),
            new("Minibüs", "A32", 21, "Küçükçekmece|Avcılar Merkez|Balıkyolu"),
            new("Minibüs", "A34", 14, "Cebeci|Küçükköy|Gaziosmanpaşa|Eyüpsultan"),
            new("Minibüs", "A35", 24, "Küçükçekmece|İkitelli Sanayi|Mehmet Akif (Küçükçekmece)"),
            new("Minibüs", "A36", 34, "Küçükçekmece|Kayabaşı|Tahtakale"),
            new("Minibüs", "A37", 36, "Küçükköy|Gaziosmanpaşa"),
            new("Minibüs", "A41", 30, "Bağcılar Meydan|Sultangazi|Habipler"),
            new("Minibüs", "A42", 16, "Sefaköy|Florya|Yeşilköy"),
            new("Minibüs", "A43", 71, "Avcılar Merkez|Esenyurt Meydan"),
            new("Minibüs", "A45", 12, "Bakırköy|Osmaniye"),
            new("Minibüs", "A46", 39, "Şirinevler|Halkalı|Başakşehir"),
            new("Minibüs", "A47", 39, "Halkalı|Onurkent|Kayaşehir Merkez"),
            new("Minibüs", "A48", 71, "Topkapı|Otogar"),
            new("Minibüs", "A49", 41, "Güvercintepe|Şahintepe|Tahtakale"),
            new("Minibüs", "A71", 11, "Bakırköy|Ataköy"),
            new("Minibüs", "A74", 22, "Habipler|Sultangazi|Gaziosmanpaşa"),
            new("Minibüs", "B33", 10, "Osmanbey|Çağlayan|Gültepe|4.Levent"),
            new("Minibüs", "B34", 21, "Şişhane|Osmanbey"),
            new("Minibüs", "B43", 15, "Osmanbey|Kağıthane|Güzeltepe"),
            new("Minibüs", "B46", 55, "Topkapı|Seyrantepe"),
            new("Minibüs", "BL100", 36, "Büyükçekmece|Beykent"),
            new("Minibüs", "BL101", 67, "Büyükçekmece|Esenyurt Meydan"),
            new("Minibüs", "BL109", 28, "Gürpınar|Yakuplu|Beylikdüzü Belediye"),
            new("Minibüs", "BL110", 101, "Büyükçekmece|Türkoba"),
            new("Minibüs", "BL311", 66, "Silivri|Alipaşa"),
            new("Minibüs", "BL318", 60, "Silivri|Çanta"),
            new("Minibüs", "ÇTC01", 59, "Çatalca|İhsaniye"),
            new("Minibüs", "ÇTC02", 58, "Çatalca|Ovayenice"),
            new("Minibüs", "ÇTC05", 40, "Çatalca|Muratbey"),
            // Dolmuş ve minibüs (elle eklendi, İBB verisinde değil): güzergâh ve süreler yaklaşık
            new("Dolmuş", "Taksim-Kurtuluş", 4, "Taksim|Harbiye|Pangaltı|Feriköy|Kurtuluş"),
            new("Dolmuş", "Kadıköy-Bostancı", 5, "Kadıköy|Kızıltoprak:8|Selamiçeşme|Caddebostan|Suadiye|Bostancı"),
            new("Dolmuş", "Taksim-Bakırköy", 15, "Taksim|Aksaray|Zeytinburnu|Bakırköy:10"),
            new("Minibüs", "Üsküdar-Ümraniye", 5, "Üsküdar|Bağlarbaşı|Altunizade|Kısıklı|Bulgurlu|Ümraniye"),
            new("Minibüs", "Kadıköy-Pendik", 7, "Kadıköy|Göztepe:12|Bostancı:8|Maltepe:8|Cevizli:5|Kartal:6|Pendik:8"),
            new("Minibüs", "Bostancı-Dudullu", 10, "Bostancı|Kozyatağı:8|Dudullu:12"),
        };

        // Tekil bağlantılar: (kaynak, hedef, araç, hat, dk)
        public static readonly SingleSpec[] Singles =
        {
            new("Kadıköy", "Eminönü", "Vapur", "Kadıköy-Eminönü", 25),
            new("Kadıköy", "Karaköy", "Vapur", "Kadıköy-Karaköy", 20),
            new("Kadıköy", "Beşiktaş", "Vapur", "Kadıköy-Beşiktaş", 20),
            new("Üsküdar", "Eminönü", "Vapur", "Üsküdar-Eminönü", 20),
            new("Üsküdar", "Karaköy", "Vapur", "Üsküdar-Karaköy", 15),
            new("Üsküdar", "Beşiktaş", "Vapur", "Üsküdar-Beşiktaş", 15),
            new("Üsküdar", "Kabataş", "Vapur", "Üsküdar-Kabataş", 15),
            new("Bostancı", "Büyükada", "Vapur", "Bostancı-Adalar", 30),
            new("Hacıosman", "Sarıyer", "Otobüs", "Sarıyer", 15),
            new("Boğaziçi Üniversitesi", "Rumelihisarı", "Otobüs", "Hisarüstü", 8),
            new("Beşiktaş", "Taksim", "Otobüs", "Dolmabahçe", 15),
            new("Beşiktaş", "Maçka", "Otobüs", "Maçka", 10),
            new("Kadıköy", "Üsküdar", "Otobüs", "Sahil", 20),
            new("Eminönü", "Sirkeci", "Yürüme", "", 5),
            new("Vezneciler", "Beyazıt", "Yürüme", "", 5),
            new("Kadıköy", "Söğütlüçeşme", "Yürüme", "", 15),
            new("Zincirlikuyu", "Gayrettepe", "Yürüme", "", 8),
            new("Tünel", "Şişhane", "Yürüme", "", 3),
            new("Kabataş", "Kadıköy", "Vapur", "Kabataş-Kadıköy", 20),
            new("Kartal", "Büyükada", "Vapur", "Kartal-Adalar", 30),
            new("Esenyurt Meydan", "Avcılar Merkez", "Otobüs", "Esenyurt", 12),
            new("Sancaktepe", "Sultanbeyli", "Otobüs", "Sultanbeyli", 10),
            new("Osmanbey", "Nişantaşı", "Yürüme", "", 7),
            new("Nişantaşı", "Maçka", "Yürüme", "", 8),
            new("Taksim", "Cihangir", "Yürüme", "", 8),
            new("Taksim", "Harbiye", "Yürüme", "", 7),
            new("Harbiye", "Taşkışla", "Yürüme", "", 3),
            new("Şişhane", "Galata", "Yürüme", "", 5),
            new("Karaköy", "Galata", "Yürüme", "", 7),
            new("Sultanahmet", "Kumkapı", "Yürüme", "", 12),
            new("Seyrantepe", "Vadistanbul", "Yürüme", "", 5),
            new("Kadıköy", "Haydarpaşa", "Yürüme", "", 10),
            new("Moda", "Kalamış", "Yürüme", "", 15),
            new("Kasımpaşa", "Şişhane", "Yürüme", "", 12),
            new("Vezneciler", "Saraçhane", "Yürüme", "", 8),
            new("Taşkışla", "Taksim", "Yürüme", "", 5),
            new("Bakırköy", "Bakırköy İDO", "Yürüme", "", 8),
            new("Bakırköy", "İncirli", "Yürüme", "", 20),
            new("Uzunçayır", "Ünalan", "Yürüme", "", 3),
        };
    }
}
