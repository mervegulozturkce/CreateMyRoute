# İstanbul durak / bağlantı CSV üretici (uygulamanın parçası değil, veri hazırlama aracı).
# Kullanım (depo kökünden): python tools/gen.py CreateMyRoute/Data
import sys, os
from collections import defaultdict, deque

# (araç, hat, varsayılan dk, "Durak|Durak:dk|...")
LINES = [
    ("Marmaray", "Marmaray", 3, "Halkalı|Mustafa Kemal|Küçükçekmece|Florya|Florya Akvaryum|Yeşilköy|Yeşilyurt|Ataköy|Bakırköy|Yenimahalle|Zeytinburnu|Kazlıçeşme|Yenikapı|Sirkeci:4|Üsküdar:4|Ayrılık Çeşmesi|Söğütlüçeşme|Feneryolu|Göztepe|Erenköy|Suadiye|Bostancı|Küçükyalı|İdealtepe|Süreyya Plajı|Maltepe|Cevizli|Atalar|Başak|Kartal|Yunus|Pendik|Kaynarca|Tersane|Güzelyalı|Aydıntepe|İçmeler|Tuzla|Çayırova|Fatih (Gebze)|Osmangazi|Darıca|Gebze"),
    ("Metro", "M1A", 2, "Yenikapı|Aksaray|Emniyet-Fatih|Topkapı|Bayrampaşa-Maltepe|Sağmalcılar|Kocatepe|Otogar|Terazidere|Davutpaşa-YTÜ|Merter|Zeytinburnu|İncirli|Bahçelievler|Şirinevler|Yenibosna|DTM-İstanbul Fuar Merkezi|Atatürk Havalimanı"),
    ("Metro", "M1B", 2, "Otogar|Esenler|Menderes|Üçyüzlü|Bağcılar Meydan|Kirazlı"),
    ("Metro", "M2", 2, "Yenikapı|Vezneciler|Haliç|Şişhane|Taksim|Osmanbey|Mecidiyeköy|Gayrettepe|Levent|4.Levent|Sanayi Mahallesi|İTÜ-Ayazağa|Atatürk Oto Sanayi|Darüşşafaka|Hacıosman:3"),
    ("Metro", "M2", 3, "Sanayi Mahallesi|Seyrantepe"),
    ("Metro", "M3", 2, "Bakırköy İDO|Özgürlük Meydanı|İncirli|Haznedar|İlkyuva|Molla Gürani|Yıldıztepe|Kirazlı|Yenimahalle (Bağcılar)|Mahmutbey|İSTOÇ|İkitelli Sanayi|Turgut Özal|Siteler|Başak Konutları|Başakşehir|Onurkent|Şehir Hastanesi|Toplu Konutlar|Kayaşehir Merkez"),
    ("Metro", "M4", 2, "Kadıköy|Ayrılık Çeşmesi|Acıbadem|Ünalan|Göztepe|Yenisahra|Kozyatağı|Bostancı|Küçükyalı|Maltepe|Huzurevi|Gülsuyu|Esenkent|Hastane-Adliye|Soğanlık|Kartal|Yakacık-Adnan Kahveci|Pendik|Tavşantepe|Fevzi Çakmak-Hastane|Yayalar-Şeyhli|Kurtköy|Sabiha Gökçen Havalimanı:3"),
    ("Metro", "M5", 2, "Üsküdar|Fıstıkağacı|Bağlarbaşı|Altunizade|Kısıklı|Bulgurlu|Ümraniye|Çarşı|Yamanevler|Çakmak|Ihlamurkuyu|Altınşehir|İmam Hatip Lisesi|Dudullu|Necip Fazıl|Çekmeköy|Meclis|Sarıgazi|Sancaktepe|Samandıra Merkez"),
    ("Metro", "M6", 2, "Levent|Nispetiye|Etiler|Boğaziçi Üniversitesi"),
    ("Metro", "M7", 2, "Mecidiyeköy|Çağlayan|Kağıthane|Nurtepe|Alibeyköy|Çırçır Mahallesi|Veysel Karani-Akşemsettin|Yeşilpınar|Kazım Karabekir|Yenimahalle (Bağcılar)|Karadeniz Mahallesi|Tekstilkent-Giyimkent|Oruç Reis|Göztepe Mahallesi|Mahmutbey"),
    ("Metro", "M8", 2, "Bostancı|Emin Ali Paşa|Ayşekadın|Kozyatağı|Küçükbakkalköy|İçerenköy|Kayışdağı|Mevlana|İMES|MODOKO|Dudullu|Huzur|Parseller"),
    ("Metro", "M11", 4, "Gayrettepe|Kağıthane|Hasdal|Kemerburgaz:5|Göktürk|İhsaniye:5|İstanbul Havalimanı:8"),
    ("Tramvay", "T1", 2, "Kabataş|Fındıklı|Tophane|Karaköy|Eminönü|Sirkeci|Gülhane|Sultanahmet|Çemberlitaş|Beyazıt|Laleli|Aksaray|Yusufpaşa|Haseki|Fındıkzade|Çapa|Pazartekke|Topkapı|Cevizlibağ|Merkezefendi|Seyitnizam|Mithatpaşa|Zeytinburnu|Mehmet Akif|Merter Tekstil Merkezi|Güngören|Akıncılar|Soğanlı|Bağcılar Meydan"),
    ("Tramvay", "T2", 3, "Taksim|Galatasaray|Tünel"),
    ("Tramvay", "T3", 3, "Kadıköy|Altıyol|Bahariye Caddesi|Moda:4"),
    ("Tramvay", "T4", 2, "Topkapı|Fetihkapı|Vatan|Edirnekapı|Şehitlik|Demirkapı|Topçular|Rami|Uluyol Bereç|Sağmalcılar|Bosna Çukurçeşme|Ali Fuat Başgil|Taşköprü|Karadeniz|Kiptaş Venezia|Cumhuriyet Mahallesi|50. Yıl-Baştabya|Hacı Şükrü|Sultançiftliği"),
    ("Tramvay", "T5", 3, "Eminönü|Küçükpazar|Cibali|Fener|Balat|Ayvansaray|Feshane|Eyüpsultan|Alibeyköy"),
    ("Füniküler", "F1", 3, "Kabataş|Taksim"),
    ("Füniküler", "F2", 2, "Karaköy|Tünel"),
    ("Teleferik", "TF1", 4, "Maçka|Taşkışla"),
    ("Teleferik", "TF2", 3, "Eyüpsultan|Piyer Loti"),
    ("Metrobüs", "34", 3, "Beylikdüzü Sondurak|Hadımköy|Cumhuriyet Mahallesi (Beylikdüzü)|Beylikdüzü Belediye|Beykent|Güzelyurt|Haramidere|Haramidere Sanayi|Saadetdere Mahallesi|Mustafa Kemal Paşa|Cihangir Üniversite Mahallesi|Avcılar Merkez|Şükrübey|İBB Sosyal Tesisler|Küçükçekmece|Cennet Mahallesi|Florya|Beşyol|Sefaköy|Yenibosna|Şirinevler|Bahçelievler|İncirli|Zeytinburnu|Merkezefendi|Cevizlibağ|Topkapı|Bayrampaşa-Maltepe|Vatan|Edirnekapı|Ayvansaray|Halıcıoğlu|Okmeydanı|Darülaceze-Perpa|Okmeydanı Hastane|Çağlayan|Mecidiyeköy|Zincirlikuyu|Burhaniye:6|Altunizade|Acıbadem|Uzunçayır|Fikirtepe|Söğütlüçeşme"),
    ("Vapur", "Adalar", 15, "Kabataş|Kınalıada:35|Burgazada|Heybeliada|Büyükada"),
    ("Otobüs", "Sahil", 5, "Kabataş|Beşiktaş:8|Ortaköy:6|Kuruçeşme:4|Arnavutköy|Bebek|Rumelihisarı|Emirgan:6|İstinye:6|Yeniköy:6|Tarabya:6|Sarıyer:10"),
    ("Otobüs", "Sahil", 5, "Üsküdar|Kuzguncuk:6|Beylerbeyi:4|Çengelköy|Kandilli|Anadolu Hisarı|Kanlıca|Çubuklu:6|Paşabahçe|Beykoz:6"),

    # ---------- Genişletme: yeni metro, vapur ve otobüs hatları ----------
    ("Metro", "M9", 2, "Ataköy|Yenibosna|Çobançeşme|29 Ekim Cumhuriyet|Doğu Sanayi|Mimar Sinan|15 Temmuz|Halkalı Caddesi|Atatürk Mahallesi|Bahariye|MASKO|İkitelli Sanayi|Ziya Gökalp Mahallesi|Olimpiyat"),
    ("Vapur", "Haliç", 5, "Üsküdar|Karaköy:15|Kasımpaşa:8|Fener:7|Hasköy:4|Balat:4|Ayvansaray|Sütlüce|Eyüpsultan"),
    ("Vapur", "Boğaz", 15, "Eminönü|Beşiktaş|Kanlıca:30|Sarıyer:20|Rumeli Kavağı:10|Anadolu Kavağı:5"),
    # Anadolu yakası
    ("Otobüs", "Bağdat Caddesi", 4, "Kadıköy|Kızıltoprak:8|Selamiçeşme:6|Caddebostan|Şaşkınbakkal|Suadiye|Bostancı:5"),
    ("Otobüs", "Fenerbahçe", 4, "Kızıltoprak|Kalamış|Fenerbahçe"),
    ("Otobüs", "Harem", 4, "Üsküdar|Salacak|Harem|Haydarpaşa:6|Kadıköy:5"),
    ("Otobüs", "Çamlıca", 6, "Bağlarbaşı|Küçük Çamlıca|Büyük Çamlıca|Kısıklı:5"),
    ("Otobüs", "Ataşehir", 6, "Kozyatağı|Ataşehir|Kayışdağı:5|Batı Ataşehir|Ümraniye:5"),
    ("Otobüs", "Kavacık", 7, "Anadolu Hisarı|Kavacık:5|Ümraniye:12"),
    ("Otobüs", "Şile", 10, "Çekmeköy|Taşdelen|Alemdağ|Ömerli:15|Şile:30"),
    ("Otobüs", "Riva", 10, "Beykoz|Anadolu Kavağı|Poyrazköy|Riva:20"),
    ("Otobüs", "Polonezköy", 25, "Beykoz|Polonezköy"),
    ("Otobüs", "Sultanbeyli", 10, "Samandıra Merkez|Sultanbeyli|Kurtköy"),
    ("Otobüs", "Tuzla", 8, "Tuzla|Aydınlı|Orhanlı"),
    # Avrupa yakası
    ("Otobüs", "Sahil Yolu", 5, "Yenikapı|Kumkapı|Samatya|Yedikule|Kazlıçeşme:4"),
    ("Otobüs", "Cerrahpaşa", 5, "Aksaray|Cerrahpaşa|Samatya"),
    ("Otobüs", "Fatih", 4, "Eminönü|Unkapanı|Saraçhane|Fatih|Edirnekapı:5"),
    ("Otobüs", "Gaziosmanpaşa", 6, "Edirnekapı|Rami|Gaziosmanpaşa|Yeşilpınar:5|Sultangazi:8|Cebeci|Habipler"),
    ("Otobüs", "Arnavutköy", 10, "Habipler|Bolluca|Arnavutköy Merkez|İstanbul Havalimanı:20"),
    ("Otobüs", "Kurtuluş", 5, "Taksim|Kurtuluş|Feriköy|Osmanbey"),
    ("Otobüs", "Yıldız", 4, "Beşiktaş|Yıldız|Balmumcu|Zincirlikuyu"),
    ("Otobüs", "Etiler", 10, "Bebek|Etiler"),
    ("Otobüs", "Maslak", 5, "4.Levent|Maslak|Darüşşafaka:6"),
    ("Otobüs", "Gültepe", 5, "Kağıthane|Gültepe|Çeliktepe|Levent"),
    ("Otobüs", "Kilyos", 10, "Sarıyer|Zekeriyaköy:15|Kilyos"),
    ("Otobüs", "Garipçe", 10, "Sarıyer|Rumeli Kavağı|Garipçe:12"),
    ("Otobüs", "Belgrad Ormanı", 10, "Sarıyer|Bahçeköy|Kemerburgaz:12"),
    ("Otobüs", "Esenler", 6, "Esenler|Atışalanı|Güngören"),
    ("Otobüs", "Kocasinan", 6, "Bahçelievler|Kocasinan|Bağcılar Meydan"),
    ("Otobüs", "Güneşli", 7, "Bağcılar Meydan|Güneşli|Mahmutbey"),
    ("Otobüs", "Esenyurt", 8, "Haramidere|Esenyurt Meydan|Kıraç:10"),
    ("Otobüs", "Ambarlı", 6, "Avcılar Merkez|Ambarlı|Beylikdüzü Belediye:8"),
    ("Otobüs", "Gürpınar", 6, "Beylikdüzü Belediye|Yakuplu|Gürpınar"),
    ("Otobüs", "Silivri", 12, "Beylikdüzü Sondurak|Mimarsinan (Büyükçekmece)|Büyükçekmece:8|Selimpaşa:15|Silivri:15"),
    ("Otobüs", "Çatalca", 25, "Büyükçekmece|Çatalca"),

    # ---------- Genişletme 2: semt içi otobüs hatları (metro / Marmaray olmayan mahalleler) ----------
    # Anadolu yakası
    ("Otobüs", "Aydos", 8, "Sultanbeyli|Aydos Ormanı:10|Yakacık-Adnan Kahveci:12"),
    ("Otobüs", "Paşaköy", 8, "Sultanbeyli|Paşaköy"),
    ("Otobüs", "Uğurmumcu", 5, "Kartal|Uğurmumcu|Yakacık-Adnan Kahveci:6"),
    ("Otobüs", "Başıbüyük", 7, "Maltepe|Başıbüyük:8|Esenkent:6"),
    ("Otobüs", "Yenişehir", 8, "Pendik|Yenişehir:10|Kurtköy"),
    ("Otobüs", "Koşuyolu", 5, "Kadıköy|Hasanpaşa|Koşuyolu|Acıbadem:4"),
    ("Otobüs", "Ferhatpaşa", 5, "Ataşehir|Barbaros:4|Ferhatpaşa|Kayışdağı"),
    ("Otobüs", "Şerifali", 6, "Ümraniye|Tepeüstü|Şerifali|Dudullu:5"),
    ("Otobüs", "Taşdelen", 8, "Sarıgazi|Taşdelen"),
    ("Otobüs", "Acarkent", 9, "Beykoz|Acarkent:10|Kavacık:8"),
    ("Otobüs", "Burhaniye", 6, "Beylerbeyi|Burhaniye|Altunizade:5"),
    # Avrupa yakası
    ("Otobüs", "Bahçeşehir", 12, "Kayaşehir Merkez|Bahçeşehir|Esenyurt Meydan:15"),
    ("Otobüs", "Atakent", 6, "Halkalı|Atakent:5|İkitelli Sanayi:10"),
    ("Otobüs", "Kanarya", 5, "Küçükçekmece|Kanarya|Sefaköy:6"),
    ("Otobüs", "İslambey", 4, "Eyüpsultan|İslambey|Silahtarağa|Alibeyköy"),
    ("Otobüs", "Talatpaşa", 4, "Gültepe|Talatpaşa|Okmeydanı:5"),
    ("Otobüs", "Gürsel", 5, "Kağıthane|Gürsel:4|Seyrantepe:6"),
    ("Otobüs", "Fulya", 5, "Mecidiyeköy|Fulya|Balmumcu"),
    ("Otobüs", "Ulus", 7, "Ortaköy|Ulus:8|Etiler:6"),
    ("Otobüs", "Akatlar", 5, "Levent|Akatlar|Etiler:4"),
    ("Otobüs", "Tarlabaşı", 5, "Taksim|Tarlabaşı:4|Kasımpaşa:8"),
    ("Otobüs", "Küçükköy", 6, "Gaziosmanpaşa|Küçükköy|Cebeci"),
    ("Otobüs", "Gazi", 8, "Sultangazi|Gazi Mahallesi"),
    ("Otobüs", "Beştelsiz", 5, "Zeytinburnu|Beştelsiz|Seyitnizam"),
    ("Otobüs", "Siyavuşpaşa", 5, "Şirinevler|Siyavuşpaşa"),

    # ---------- Genişletme 3: ilçe ilçe mahalle hatları ----------
    # Uçlar mevcut raylı / metrobüs duraklarına bağlanır. Süreler yaklaşıktır.
    # Aynı adlı mahalleler parantezle ayrılır: "Yalı (Kartal)", "Yalı (Maltepe)".
    # Arnavutköy
    ("Otobüs", "Arnavutköy 1", 6, "Arnavutköy Merkez|Taşoluk|Haraççı|Hadımköy:8"),
    ("Otobüs", "Arnavutköy 2", 7, "Arnavutköy Merkez|Boyalık|Baklalı|Durusu:12|Karaburun:12"),
    ("Otobüs", "Arnavutköy 3", 7, "İstanbul Havalimanı|Tayakadın:8|Yeniköy (Arnavutköy)|Sazlıbosna|Dursunköy|Arnavutköy Merkez"),
    ("Otobüs", "Arnavutköy 4", 6, "Bolluca|Yeşilbayır|Hastane (Arnavutköy)|Arnavutköy Merkez"),
    # Ataşehir
    ("Otobüs", "Ataşehir 1", 4, "Ataşehir|Atatürk (Ataşehir)|Aşık Veysel|Esatpaşa|Kayışdağı"),
    ("Otobüs", "Ataşehir 2", 4, "Batı Ataşehir|Fetih (Ataşehir)|İnönü (Ataşehir)|Yeni Çamlıca|Örnek|Ümraniye"),
    # Avcılar
    ("Otobüs", "Avcılar 1", 4, "Avcılar Merkez|Denizköşkler|Gümüşpala|Firuzköy|Üniversite (Avcılar)|Ambarlı"),
    ("Otobüs", "Avcılar 2", 4, "Avcılar Merkez|Tahtakale (Avcılar)|Yeşilkent|Saadetdere Mahallesi"),
    # Bağcılar
    ("Otobüs", "Bağcılar 1", 4, "Bağcılar Meydan|Kemalpaşa|Yavuzselim|Hürriyet (Bağcılar)|Güneşli"),
    ("Otobüs", "Bağcılar 2", 4, "Kirazlı|Bağlar|Çınar (Bağcılar)|Evren|Yenigün|Mahmutbey"),
    ("Otobüs", "Bağcılar 3", 4, "Bağcılar Meydan|Fevzi Çakmak (Bağcılar)|100. Yıl|Demirkapı"),
    # Bahçelievler
    ("Otobüs", "Bahçelievler", 4, "Bahçelievler|Zafer (Bahçelievler)|Cumhuriyet (Bahçelievler)|Hürriyet (Bahçelievler)|Yenibosna"),
    # Bakırköy
    ("Otobüs", "Bakırköy 1", 4, "Bakırköy|Zuhuratbaba|Cevizlik|Kartaltepe|Osmaniye|Merter"),
    ("Otobüs", "Bakırköy 2", 4, "Bakırköy|Sakızağacı|Zeytinlik|Şenlikköy|Basınköy|Florya"),
    # Başakşehir
    ("Otobüs", "Başakşehir 1", 5, "Başakşehir|Altınşehir (Başakşehir)|Güvercintepe|Şahintepe|Kayabaşı|Kayaşehir Merkez"),
    ("Otobüs", "Başakşehir 2", 8, "Kayaşehir Merkez|Şamlar"),
    # Bayrampaşa
    ("Otobüs", "Bayrampaşa 1", 4, "Bayrampaşa-Maltepe|Yıldırım|Muratpaşa|İsmetpaşa|Kocatepe"),
    ("Otobüs", "Bayrampaşa 2", 4, "Sağmalcılar|Altıntepsi|Cevatpaşa|Yenidoğan (Bayrampaşa)|Terazidere"),
    # Beşiktaş
    ("Otobüs", "Beşiktaş 1", 3, "Beşiktaş|Sinanpaşa|Cihannüma|Türkali|Vişnezade|Dikilitaş|Balmumcu"),
    ("Otobüs", "Beşiktaş 2", 3, "Beşiktaş|Abbasağa|Mecidiye|Muradiye|Yıldız"),
    ("Otobüs", "Beşiktaş 3", 4, "Gayrettepe|Levazım|Kültür|Ulus"),
    ("Otobüs", "Beşiktaş 4", 4, "4.Levent|Konaklar"),
    # Beykoz
    ("Otobüs", "Beykoz 1", 5, "Beykoz|Yalıköy|Ortaçeşme|Soğuksu|Akbaba:8|Göllü:8|Polonezköy:10"),
    ("Otobüs", "Beykoz 2", 4, "Kavacık|Rüzgarlıbahçe|Çiğdem|İncirköy|Çubuklu"),
    ("Otobüs", "Beykoz 3", 5, "Paşabahçe|Çengeldere|Tokatköy|Alibahadır:8|Paşamandıra:8|Riva:15"),
    ("Otobüs", "Beykoz 4", 4, "Kavacık|Göksu|Anadolu Hisarı"),
    # Beylikdüzü
    ("Otobüs", "Beylikdüzü 1", 4, "Beylikdüzü Belediye|Barış|Büyükşehir|Kavaklı|Dereağzı|Beylikdüzü Sondurak"),
    ("Otobüs", "Beylikdüzü 2", 4, "Beylikdüzü Belediye|Marmara (Beylikdüzü)|Sahil (Beylikdüzü)|Adnan Kahveci (Beylikdüzü)|Yakuplu"),
    # Beyoğlu
    ("Otobüs", "Beyoğlu 1", 4, "Taksim|Gümüşsuyu|Firuzağa|Kılıçali Paşa|Tophane"),
    ("Otobüs", "Beyoğlu 2", 3, "Şişhane|Asmalımescit|Tomtom|Galatasaray"),
    ("Otobüs", "Beyoğlu 3", 4, "Taksim|Dolapdere|Hacıahmet|Piyalepaşa|Okmeydanı"),
    ("Otobüs", "Beyoğlu 4", 4, "Kasımpaşa|Kulaksız|Kaptanpaşa|Fetihtepe|Örnektepe|Sütlüce"),
    ("Otobüs", "Beyoğlu 5", 3, "Taksim|Kalyoncu Kulluğu|Tarlabaşı"),
    # Büyükçekmece
    ("Otobüs", "Büyükçekmece 1", 5, "Büyükçekmece|Dizdariye|Pınartepe|Batıköy|Kumburgaz:6|Selimpaşa:8"),
    ("Otobüs", "Büyükçekmece 2", 6, "Büyükçekmece|Alkent 2000|Türkoba|Muratbey|Karaağaç"),
    ("Otobüs", "Büyükçekmece 3", 5, "Kumburgaz|Kamiloba|Sinanoba"),
    # Çatalca
    ("Otobüs", "Çatalca 1", 10, "Çatalca|Ovayenice:8|Subaşı"),
    ("Otobüs", "Çatalca 2", 10, "Çatalca|Gökçeali|İnceğiz"),
    # Çekmeköy
    ("Otobüs", "Çekmeköy 1", 4, "Çekmeköy|Hamidiye (Çekmeköy)|Nişantepe|Çatalmeşe|Alemdağ"),
    ("Otobüs", "Çekmeköy 2", 4, "Çekmeköy|Ekşioğlu|Hüseyinli|Kirazlıdere|Taşdelen"),
    ("Otobüs", "Çekmeköy 3", 8, "Alemdağ|Reşadiye|Sırapınar|Ömerli"),
    ("Otobüs", "Çekmeköy 4", 4, "Taşdelen|Soğukpınar|Çamlık (Çekmeköy)|Aydınlar|Çekmeköy"),
    # Esenler
    ("Otobüs", "Esenler 1", 4, "Esenler|Tuna|Turgutreis (Esenler)|Nine Hatun|Havaalanı (Esenler)|Atışalanı"),
    ("Otobüs", "Esenler 2", 4, "Menderes|Birlik|Namık Kemal (Esenler)|Kemer (Esenler)|Davutpaşa-YTÜ"),
    # Esenyurt
    ("Otobüs", "Esenyurt 1", 4, "Esenyurt Meydan|İncirtepe|Battalgazi|Orhan Gazi|Selahaddin Eyyubi|Kıraç"),
    ("Otobüs", "Esenyurt 2", 4, "Esenyurt Meydan|Akevler|Ardıçlı|Gökevler|Yenikent|Bahçeşehir"),
    ("Otobüs", "Esenyurt 3", 4, "Haramidere|Bağlarçeşme|Balıkyolu|Koza|Pınar (Esenyurt)|Esenyurt Meydan"),
    ("Otobüs", "Esenyurt 4", 4, "Esenyurt Meydan|Mehterçeşme|Piri Reis|Sultaniye|Üçevler|Akçaburgaz|Kıraç"),
    # Eyüpsultan
    ("Otobüs", "Eyüpsultan 1", 4, "Eyüpsultan|Defterdar|Nişancı|Düğmeciler|Rami"),
    ("Otobüs", "Eyüpsultan 2", 4, "Alibeyköy|Karadolap|Güzeltepe|Akpınar (Eyüpsultan)|Göktürk:8"),
    ("Otobüs", "Eyüpsultan 3", 4, "Alibeyköy|Emniyettepe|Yeşilpınar"),
    ("Otobüs", "Eyüpsultan 4", 8, "Kemerburgaz|Odayeri|Ağaçlı:10"),
    ("Otobüs", "Eyüpsultan 5", 6, "Göktürk|Pirinççi|Işıklar|Kemerburgaz"),
    ("Otobüs", "Eyüpsultan 6", 4, "Rami|Sakarya (Eyüpsultan)|Topçular"),
    # Fatih
    ("Otobüs", "Fatih 1", 3, "Eminönü|Tahtakale|Süleymaniye|Mercan|Beyazıt"),
    ("Otobüs", "Fatih 2", 3, "Unkapanı|Zeyrek|Atikali|Çarşamba|Fener"),
    ("Otobüs", "Fatih 3", 3, "Fatih|Karagümrük|Draman|Edirnekapı"),
    ("Otobüs", "Fatih 4", 3, "Fatih|Hırka-i Şerif|Seyyid Ömer|Fındıkzade"),
    ("Otobüs", "Fatih 5", 3, "Sultanahmet|Cankurtaran|Küçük Ayasofya|Kadırga|Kumkapı"),
    ("Otobüs", "Fatih 6", 3, "Çemberlitaş|Binbirdirek|Küçük Ayasofya"),
    ("Otobüs", "Fatih 7", 4, "Cerrahpaşa|Kocamustafapaşa|Silivrikapı|Mevlanakapı|Topkapı"),
    ("Otobüs", "Fatih 8", 3, "Pazartekke|Şehremini|Silivrikapı"),
    # Gaziosmanpaşa
    ("Otobüs", "Gaziosmanpaşa 1", 4, "Gaziosmanpaşa|Pazariçi|Şemsipaşa|Yıldıztabya|Karlıtepe|Küçükköy"),
    ("Otobüs", "Gaziosmanpaşa 2", 4, "Gaziosmanpaşa|Sarıgöl|Karayolları|Karadeniz Mahallesi"),
    # Güngören
    ("Otobüs", "Güngören 1", 4, "Güngören|Gençosman|Mareşal Çakmak|Güneştepe|Güven|Tozkoparan|Merter"),
    ("Otobüs", "Güngören 2", 4, "Haznedar|Mehmet Nesih Özmen|Güngören"),
    # Kadıköy
    ("Otobüs", "Kadıköy 1", 3, "Kadıköy|Osmanağa|Rasimpaşa|Yeldeğirmeni|Haydarpaşa"),
    ("Otobüs", "Kadıköy 2", 4, "Kızıltoprak|Zühtüpaşa|Söğütlüçeşme"),
    ("Otobüs", "Kadıköy 3", 4, "Göztepe|Merdivenköy|Sahrayıcedit|Kozyatağı"),
    ("Otobüs", "Kadıköy 4", 4, "Fikirtepe|Dumlupınar|Eğitim|Hasanpaşa"),
    # Kağıthane
    ("Otobüs", "Kağıthane 1", 4, "Kağıthane|Hamidiye (Kağıthane)|Yahya Kemal|Telsizler|Şirintepe|Nurtepe"),
    ("Otobüs", "Kağıthane 2", 4, "Gültepe|Ortabayır|Harmantepe|Emniyetevleri|Seyrantepe"),
    ("Otobüs", "Kağıthane 3", 4, "Çağlayan|Yeşilce|Sultan Selim|Seyrantepe"),
    # Kartal
    ("Otobüs", "Kartal 1", 4, "Kartal|Kordonboyu|Yalı (Kartal)|Orhantepe|Cevizli"),
    ("Otobüs", "Kartal 2", 4, "Kartal|Topselvi|Çavuşoğlu|Petrol İş|Esentepe (Kartal)|Uğurmumcu"),
    ("Otobüs", "Kartal 3", 4, "Yakacık-Adnan Kahveci|Gümüşpınar|Karlıktepe|Soğanlık"),
    # Küçükçekmece
    ("Otobüs", "Küçükçekmece 1", 4, "Küçükçekmece|İnönü (Küçükçekmece)|Tevfikbey|Sefaköy"),
    ("Otobüs", "Küçükçekmece 2", 5, "Halkalı|Sultanmurat|Yeşilova|Yarımburgaz:8"),
    # Maltepe
    ("Otobüs", "Maltepe 1", 4, "Maltepe|Feyzullah|Altayçeşme|Girne|Altıntepe|Küçükyalı"),
    ("Otobüs", "Maltepe 2", 5, "Maltepe|Yalı (Maltepe)|Büyükbakkalköy:6|Zümrütevler|Gülsuyu"),
    ("Otobüs", "Maltepe 3", 4, "Küçükyalı|Aydınevler|Büyükbakkalköy"),
    ("Otobüs", "Maltepe 4", 4, "Gülsuyu|Gülensu|Başıbüyük"),
    # Pendik
    ("Otobüs", "Pendik 1", 4, "Pendik|Ramazanoğlu|Yeşilbağlar|Velibaba|Dolayoba|Fevzi Çakmak-Hastane"),
    ("Otobüs", "Pendik 2", 4, "Pendik|Çamçeşme|Esenyalı|Güzelyalı"),
    ("Otobüs", "Pendik 3", 4, "Kurtköy|Ahmet Yesevi|Sülüntepe|Sapanbağları|Çınardere|Pendik"),
    ("Otobüs", "Pendik 4", 5, "Kurtköy|Harmandere|Kavakpınar|Güllübağlar|Kaynarca"),
    # Sancaktepe
    ("Otobüs", "Sancaktepe 1", 4, "Sancaktepe|Hilal|Kemal Türkler|Merve|Yenidoğan (Sancaktepe)|Sarıgazi"),
    ("Otobüs", "Sancaktepe 2", 4, "Samandıra Merkez|Emek (Sancaktepe)|Safa|Yunus Emre (Sancaktepe)|Sancaktepe"),
    # Sarıyer
    ("Otobüs", "Sarıyer 1", 4, "Tarabya|Kireçburnu|Büyükdere|Sarıyer"),
    ("Otobüs", "Sarıyer 2", 5, "İstinye|Reşitpaşa|Çamlıtepe|Pınar (Sarıyer)|Maslak"),
    ("Otobüs", "Sarıyer 3", 4, "Emirgan|Baltalimanı|Rumelihisarı"),
    ("Otobüs", "Sarıyer 4", 5, "İTÜ-Ayazağa|Ayazağa|PTT Evleri|Ferahevler|Maden (Sarıyer)|Sarıyer"),
    ("Otobüs", "Sarıyer 5", 6, "Sarıyer|Kocataş|Gümüşdere:10|Kilyos"),
    ("Otobüs", "Sarıyer 6", 8, "Rumeli Kavağı|Rumelifeneri|Garipçe"),
    ("Otobüs", "Sarıyer 7", 7, "Zekeriyaköy|Uskumruköy|Demirciköy|Kilyos"),
    ("Otobüs", "Sarıyer 8", 4, "Maslak|Poligon|İstinye"),
    # Silivri
    ("Otobüs", "Silivri 1", 5, "Silivri|Alibey (Silivri)|Alipaşa|Piri Mehmet Paşa|Semizkumlar|Selimpaşa"),
    ("Otobüs", "Silivri 2", 12, "Silivri|Gümüşyaka"),
    ("Otobüs", "Silivri 3", 12, "Silivri|Değirmenköy:15|Kınalı|Çanta"),
    ("Otobüs", "Silivri 4", 6, "Silivri|Gazitepe"),
    # Sultanbeyli
    ("Otobüs", "Sultanbeyli 1", 4, "Sultanbeyli|Abdurrahmangazi|Adil|Mehmet Akif (Sultanbeyli)|Hasanpaşa (Sultanbeyli)|Aydos Ormanı:8"),
    ("Otobüs", "Sultanbeyli 2", 4, "Sultanbeyli|Mecidiye (Sultanbeyli)|Orhangazi (Sultanbeyli)|Turgut Reis (Sultanbeyli)|Kurtköy:8"),
    # Sultangazi
    ("Otobüs", "Sultangazi 1", 4, "Sultangazi|75. Yıl|Malkoçoğlu|Zübeyde Hanım|Habipler"),
    ("Otobüs", "Sultangazi 2", 4, "Sultangazi|Yayla (Sultangazi)|Eski Habipler|Gazi Mahallesi"),
    # Şile
    ("Otobüs", "Şile 1", 8, "Şile|Kumbaba"),
    ("Otobüs", "Şile 2", 40, "Şile|Ağva"),
    # Şişli
    ("Otobüs", "Şişli 1", 3, "Osmanbey|Halaskargazi|Bomonti|Feriköy"),
    ("Otobüs", "Şişli 2", 4, "Mecidiyeköy|Esentepe|Gayrettepe"),
    ("Otobüs", "Şişli 3", 4, "Mecidiyeköy|Kuştepe|Mahmut Şevket Paşa|Okmeydanı"),
    ("Otobüs", "Şişli 4", 4, "Mecidiyeköy|Gülbahar|Eskişehir|Teşvikiye|Nişantaşı"),
    ("Otobüs", "Şişli 5", 3, "Feriköy|Ergenekon|Duatepe|Bozkurt|Kurtuluş"),
    ("Otobüs", "Şişli 6", 4, "Çağlayan|Halide Edip Adıvar|İzzetpaşa|Mecidiyeköy"),
    ("Otobüs", "Şişli 7", 3, "Harbiye|Pangaltı|Osmanbey"),
    # Tuzla
    ("Otobüs", "Tuzla 1", 4, "Tuzla|Postane|Evliya Çelebi (Tuzla)|Mescit|Şifa|İçmeler"),
    ("Otobüs", "Tuzla 2", 8, "Orhanlı|Akfırat|Tepeören"),
    # Ümraniye
    ("Otobüs", "Ümraniye 1", 4, "Ümraniye|Atakent (Ümraniye)|Esenşehir|Esenevler|Tatlısu|Necip Fazıl"),
    ("Otobüs", "Ümraniye 2", 4, "Çarşı|Adem Yavuz|Armağanevler|Cemil Meriç|Dudullu"),
    ("Otobüs", "Ümraniye 3", 4, "Bulgurlu|Elmalıkent|İnkılap|Hekimbaşı|Ümraniye"),
    ("Otobüs", "Ümraniye 4", 4, "Yamanevler|Madenler|Saray (Ümraniye)|Site (Ümraniye)|Tantavi|Topağacı|Çakmak"),
    # Üsküdar
    ("Otobüs", "Üsküdar 1", 3, "Üsküdar|Ahmediye|Selamiali|Zeynep Kamil|Murat Reis|Bağlarbaşı"),
    ("Otobüs", "Üsküdar 2", 3, "Üsküdar|Doğancılar|Selimiye|Harem"),
    ("Otobüs", "Üsküdar 3", 4, "Kuzguncuk|Sultantepe|İcadiye|Bağlarbaşı"),
    ("Otobüs", "Üsküdar 4", 4, "Beylerbeyi|Küplüce|Kirazlıtepe|Ferah|Büyük Çamlıca"),
    ("Otobüs", "Üsküdar 5", 4, "Çengelköy|Kuleli|Kandilli|Küçüksu|Anadolu Hisarı"),
    ("Otobüs", "Üsküdar 6", 4, "Ünalan|Yavuz Türk|Bulgurlu"),
    # Zeytinburnu
    ("Otobüs", "Zeytinburnu 1", 4, "Zeytinburnu|Sümer|Nuripaşa|Gökalp|Merkezefendi"),
    ("Otobüs", "Zeytinburnu 2", 4, "Kazlıçeşme|Telsiz|Yeşiltepe|Çırpıcı|Veliefendi|Merter"),
    # Adalar
    ("Otobüs", "Büyükada", 6, "Büyükada|Maden (Büyükada)|Nizam"),
    # Kadıköy (devam)
    ("Otobüs", "Kadıköy 5", 3, "Kadıköy|Kuşdili|Caferağa|Moda"),
    ("Otobüs", "Kadıköy 6", 4, "Suadiye|Çiftehavuzlar|Caddebostan"),
    # Bahçelievler (devam)
    ("Otobüs", "Bahçelievler 2", 4, "Bahçelievler|Fevzi Çakmak (Bahçelievler)|Siyavuşpaşa"),
    # Küçükçekmece (devam)
    ("Otobüs", "Küçükçekmece 3", 4, "Sefaköy|Atatürk (Küçükçekmece)|Fatih (Küçükçekmece)|Cumhuriyet (Küçükçekmece)|Halkalı"),
    ("Otobüs", "Küçükçekmece 4", 4, "Küçükçekmece|Gültepe (Küçükçekmece)|Söğütlüçeşme (Küçükçekmece)|Kartaltepe (Küçükçekmece)|Sefaköy"),
    ("Otobüs", "Küçükçekmece 5", 4, "Halkalı|Mehmet Akif (Küçükçekmece)|İstasyon (Küçükçekmece)|Kemalpaşa (Küçükçekmece)|Atakent"),
    # Bağcılar (devam)
    ("Otobüs", "Bağcılar 4", 4, "Bağcılar Meydan|Merkez (Bağcılar)|Sancaktepe (Bağcılar)|Göztepe Mahallesi"),
    ("Otobüs", "Bağcılar 5", 4, "Güneşli|Barbaros (Bağcılar)|İnönü (Bağcılar)|Kirazlı"),
    # Esenyurt (devam)
    ("Otobüs", "Esenyurt 5", 4, "Esenyurt Meydan|Cumhuriyet (Esenyurt)|Atatürk (Esenyurt)|Fatih (Esenyurt)|İnönü (Esenyurt)|Saadetdere Mahallesi"),
    ("Otobüs", "Esenyurt 6", 4, "Kıraç|Yunus Emre (Esenyurt)|Zafer (Esenyurt)|Namık Kemal (Esenyurt)|Mevlana (Esenyurt)|Esenyurt Meydan"),
    ("Otobüs", "Esenyurt 7", 4, "Esenyurt Meydan|Aşık Veysel (Esenyurt)|Akşemsettin (Esenyurt)|Şehitler|Barbaros Hayrettin Paşa (Esenyurt)|İstiklal (Esenyurt)"),
    # Ataşehir (devam)
    ("Otobüs", "Ataşehir 3", 4, "Ataşehir|Mimar Sinan (Ataşehir)|Mustafa Kemal (Ataşehir)|Yenişehir (Ataşehir)|Kozyatağı"),
    # Tuzla (devam)
    ("Otobüs", "Tuzla 3", 4, "Tuzla|Cami (Tuzla)|Fatih (Tuzla)|Mimar Sinan (Tuzla)|Yayla (Tuzla)|Aydınlı"),
    ("Otobüs", "Tuzla 4", 4, "İçmeler|İstasyon (Tuzla)|Orta (Tuzla)"),
    # Pendik (devam)
    ("Otobüs", "Pendik 5", 4, "Pendik|Batı (Pendik)|Doğu (Pendik)|Orta (Pendik)|Kaynarca"),
    ("Otobüs", "Pendik 6", 4, "Pendik|Bahçelievler (Pendik)|Dumlupınar (Pendik)|Orhangazi (Pendik)|Yenişehir"),
    # Kartal (devam)
    ("Otobüs", "Kartal 4", 4, "Kartal|Cumhuriyet (Kartal)|Hürriyet (Kartal)|Yukarı (Kartal)|Ortamahalle (Kartal)|Yakacık-Adnan Kahveci"),
    ("Otobüs", "Kartal 5", 3, "Yakacık-Adnan Kahveci|Yakacık Çarşı|Yakacık Yeni"),
    # Maltepe (devam)
    ("Otobüs", "Maltepe 5", 4, "Maltepe|Bağlarbaşı (Maltepe)|Fındıklı (Maltepe)|Çınar (Maltepe)|Başıbüyük"),
    # Ümraniye (devam)
    ("Otobüs", "Ümraniye 5", 4, "Ümraniye|İstiklal (Ümraniye)|Namık Kemal (Ümraniye)|Kazım Karabekir (Ümraniye)|Mehmet Akif (Ümraniye)|Yukarı Dudullu|Dudullu"),
    ("Otobüs", "Ümraniye 6", 4, "Necip Fazıl|Aşağı Dudullu|Yeni Sanayi (Ümraniye)"),
    # Gaziosmanpaşa (devam)
    ("Otobüs", "Gaziosmanpaşa 3", 4, "Gaziosmanpaşa|Merkez (Gaziosmanpaşa)|Yenimahalle (Gaziosmanpaşa)|Bağlarbaşı (Gaziosmanpaşa)|Mevlana (Gaziosmanpaşa)|Hürriyet (Gaziosmanpaşa)|Fevzi Çakmak (Gaziosmanpaşa)|Karadeniz Mahallesi"),
    # Minibüs hatları. Kaynak: İBB Açık Veri Portalı, "Minibüs Hatları Verisi" (Kasım 2026).
    # Hat numarası ve geçtiği yerler gerçek; süre tahmini: güzergâh uzunluğu (km) x 3 dk, duraklara eşit bölündü.
    # Hat adında geçen ama listemizde olmayan mahalleler atlandı; aynı adlı başka semtler elle düzeltildi.
    # Anadolu yakası
    ("Minibüs", "BL400", 10, "Sultanbeyli|Aydos Ormanı|Kurtköy"),
    ("Minibüs", "BL401", 22, "Sultanbeyli|Sarıgazi|Dudullu"),
    ("Minibüs", "C115", 16, "Üsküdar|Çengelköy|Ümraniye"),
    ("Minibüs", "C116", 15, "Uzunçayır|Ataşehir|Ferhatpaşa"),
    ("Minibüs", "C117", 8, "Üsküdar|Koşuyolu|Acıbadem"),
    ("Minibüs", "C127", 19, "Kartal|Soğanlık|Yakacık-Adnan Kahveci|Samandıra Merkez"),
    ("Minibüs", "C308", 23, "Küçükyalı|Aydınevler|Fındıklı (Maltepe)"),
    ("Minibüs", "C310", 37, "Pendik|Aydos Ormanı"),
    ("Minibüs", "C311", 9, "Dudullu|Esenşehir|Sarıgazi|Taşdelen|Abdurrahmangazi"),
    ("Minibüs", "C312", 32, "Ümraniye|Hekimbaşı"),
    ("Minibüs", "C314", 33, "Ümraniye|Dumlupınar"),
    ("Minibüs", "C319", 86, "Küçükyalı|Gebze"),
    ("Minibüs", "C367", 9, "Beykoz|Hekimbaşı|Paşabahçe|Rüzgarlıbahçe"),
    ("Minibüs", "C50", 78, "Kadıköy|Pendik"),
    ("Minibüs", "C51", 56, "Aydınevler|Yakacık-Adnan Kahveci"),
    ("Minibüs", "C55", 29, "Kadıköy|Yenisahra|Batı Ataşehir"),
    ("Minibüs", "C56", 13, "Üsküdar|Ümraniye|Reşadiye"),
    ("Minibüs", "C57", 19, "Kadıköy|Koşuyolu|Ümraniye"),
    ("Minibüs", "C58", 13, "Maltepe|Gülsuyu|Gülensu"),
    ("Minibüs", "C64", 38, "Maltepe|Başıbüyük"),
    ("Minibüs", "C65", 39, "Kadıköy|Ümraniye"),
    ("Minibüs", "C70", 55, "Bostancı|Dudullu"),
    ("Minibüs", "C71", 28, "Kadıköy|Acıbadem"),
    ("Minibüs", "C72", 85, "Pendik|Tuzla"),
    ("Minibüs", "C76", 45, "Kadıköy|Çengelköy"),
    ("Minibüs", "C77", 23, "Ümraniye|Dudullu|Çekmeköy"),
    ("Minibüs", "C78", 17, "Kartal|Topselvi|Sapanbağları"),
    ("Minibüs", "C81", 12, "Kartal|Esentepe (Kartal)|Soğanlık|Gümüşpınar"),
    ("Minibüs", "C82", 19, "Pendik|Topselvi"),
    ("Minibüs", "C86", 79, "Kartal|Samandıra Merkez"),
    ("Minibüs", "C87", 21, "Maltepe|Esenkent"),
    ("Minibüs", "C88", 22, "Pendik|Kurtköy|Harmandere|Orhanlı"),
    ("Minibüs", "C89", 32, "Pendik|Kaynarca"),
    ("Minibüs", "C90", 40, "Kartal|Esenkent"),
    ("Minibüs", "C91", 19, "Maltepe|Zümrütevler"),
    ("Minibüs", "ŞL03", 39, "Şile|Kumbaba"),
    ("Minibüs", "ŞL18", 142, "Şile|Ağva"),
    # Avrupa yakası
    ("Minibüs", "A01", 4, "Bakırköy|Merter|Davutpaşa-YTÜ"),
    ("Minibüs", "A02", 20, "Yenibosna|Şirinevler"),
    ("Minibüs", "A03", 10, "Bakırköy|Bağcılar Meydan|Şirinevler"),
    ("Minibüs", "A07", 31, "Şirinevler|Yenibosna"),
    ("Minibüs", "A08", 16, "Küçükçekmece|Sefaköy"),
    ("Minibüs", "A10", 11, "Yenimahalle (Bağcılar)|Merter|Topkapı"),
    ("Minibüs", "A11", 11, "Cevatpaşa|Otogar|Eyüpsultan|Edirnekapı"),
    ("Minibüs", "A16", 12, "Gazi Mahallesi|Cebeci|Küçükköy|Edirnekapı"),
    ("Minibüs", "A17", 14, "Eyüpsultan|Gaziosmanpaşa|Bayrampaşa-Maltepe"),
    ("Minibüs", "A18", 18, "Bakırköy|Şirinevler|Güneşli|Mahmutbey"),
    ("Minibüs", "A19", 13, "Bakırköy|Esenler|Atışalanı|Otogar"),
    ("Minibüs", "A208", 68, "Şirinevler|Atakent"),
    ("Minibüs", "A213", 27, "Küçükçekmece|Sefaköy"),
    ("Minibüs", "A215", 53, "Sefaköy|Mehmet Akif (Küçükçekmece)"),
    ("Minibüs", "A216", 85, "Sefaköy|Kayabaşı"),
    ("Minibüs", "A239", 34, "Küçükçekmece|Avcılar Merkez"),
    ("Minibüs", "A24", 15, "Atışalanı|Esenler|Topkapı"),
    ("Minibüs", "A26", 50, "Bağcılar Meydan|Topkapı"),
    ("Minibüs", "A27", 12, "Yıldıztabya|Pazariçi|Topkapı"),
    ("Minibüs", "A29", 26, "İncirli|Bağcılar Meydan|Mahmutbey"),
    ("Minibüs", "A30", 35, "Topkapı|İSTOÇ"),
    ("Minibüs", "A31", 22, "Bakırköy|İkitelli Sanayi|Mahmutbey"),
    ("Minibüs", "A32", 21, "Küçükçekmece|Avcılar Merkez|Balıkyolu"),
    ("Minibüs", "A34", 14, "Cebeci|Küçükköy|Gaziosmanpaşa|Eyüpsultan"),
    ("Minibüs", "A35", 24, "Küçükçekmece|İkitelli Sanayi|Mehmet Akif (Küçükçekmece)"),
    ("Minibüs", "A36", 34, "Küçükçekmece|Kayabaşı|Tahtakale"),
    ("Minibüs", "A37", 36, "Küçükköy|Gaziosmanpaşa"),
    ("Minibüs", "A41", 30, "Bağcılar Meydan|Sultangazi|Habipler"),
    ("Minibüs", "A42", 16, "Sefaköy|Florya|Yeşilköy"),
    ("Minibüs", "A43", 71, "Avcılar Merkez|Esenyurt Meydan"),
    ("Minibüs", "A45", 12, "Bakırköy|Osmaniye"),
    ("Minibüs", "A46", 39, "Şirinevler|Halkalı|Başakşehir"),
    ("Minibüs", "A47", 39, "Halkalı|Onurkent|Kayaşehir Merkez"),
    ("Minibüs", "A48", 71, "Topkapı|Otogar"),
    ("Minibüs", "A49", 41, "Güvercintepe|Şahintepe|Tahtakale"),
    ("Minibüs", "A71", 11, "Bakırköy|Ataköy"),
    ("Minibüs", "A74", 22, "Habipler|Sultangazi|Gaziosmanpaşa"),
    ("Minibüs", "B33", 10, "Osmanbey|Çağlayan|Gültepe|4.Levent"),
    ("Minibüs", "B34", 21, "Şişhane|Osmanbey"),
    ("Minibüs", "B43", 15, "Osmanbey|Kağıthane|Güzeltepe"),
    ("Minibüs", "B46", 55, "Topkapı|Seyrantepe"),
    ("Minibüs", "BL100", 36, "Büyükçekmece|Beykent"),
    ("Minibüs", "BL101", 67, "Büyükçekmece|Esenyurt Meydan"),
    ("Minibüs", "BL109", 28, "Gürpınar|Yakuplu|Beylikdüzü Belediye"),
    ("Minibüs", "BL110", 101, "Büyükçekmece|Türkoba"),
    ("Minibüs", "BL311", 66, "Silivri|Alipaşa"),
    ("Minibüs", "BL318", 60, "Silivri|Çanta"),
    ("Minibüs", "ÇTC01", 59, "Çatalca|İhsaniye"),
    ("Minibüs", "ÇTC02", 58, "Çatalca|Ovayenice"),
    ("Minibüs", "ÇTC05", 40, "Çatalca|Muratbey"),
    # Dolmuş ve minibüs (elle eklendi, İBB verisinde değil): güzergâh ve süreler yaklaşık
    ("Dolmuş", "Taksim-Kurtuluş", 4, "Taksim|Harbiye|Pangaltı|Feriköy|Kurtuluş"),
    ("Dolmuş", "Kadıköy-Bostancı", 5, "Kadıköy|Kızıltoprak:8|Selamiçeşme|Caddebostan|Suadiye|Bostancı"),
    ("Dolmuş", "Taksim-Bakırköy", 15, "Taksim|Aksaray|Zeytinburnu|Bakırköy:10"),
    ("Minibüs", "Üsküdar-Ümraniye", 5, "Üsküdar|Bağlarbaşı|Altunizade|Kısıklı|Bulgurlu|Ümraniye"),
    ("Minibüs", "Kadıköy-Pendik", 7, "Kadıköy|Göztepe:12|Bostancı:8|Maltepe:8|Cevizli:5|Kartal:6|Pendik:8"),
    ("Minibüs", "Bostancı-Dudullu", 10, "Bostancı|Kozyatağı:8|Dudullu:12"),
]

# Tekil bağlantılar: (kaynak, hedef, araç, hat, dk)
SINGLE = [
    ("Kadıköy", "Eminönü", "Vapur", "Kadıköy-Eminönü", 25),
    ("Kadıköy", "Karaköy", "Vapur", "Kadıköy-Karaköy", 20),
    ("Kadıköy", "Beşiktaş", "Vapur", "Kadıköy-Beşiktaş", 20),
    ("Üsküdar", "Eminönü", "Vapur", "Üsküdar-Eminönü", 20),
    ("Üsküdar", "Karaköy", "Vapur", "Üsküdar-Karaköy", 15),
    ("Üsküdar", "Beşiktaş", "Vapur", "Üsküdar-Beşiktaş", 15),
    ("Üsküdar", "Kabataş", "Vapur", "Üsküdar-Kabataş", 15),
    ("Bostancı", "Büyükada", "Vapur", "Bostancı-Adalar", 30),
    ("Hacıosman", "Sarıyer", "Otobüs", "Sarıyer", 15),
    ("Boğaziçi Üniversitesi", "Rumelihisarı", "Otobüs", "Hisarüstü", 8),
    ("Beşiktaş", "Taksim", "Otobüs", "Dolmabahçe", 15),
    ("Beşiktaş", "Maçka", "Otobüs", "Maçka", 10),
    ("Kadıköy", "Üsküdar", "Otobüs", "Sahil", 20),
    ("Eminönü", "Sirkeci", "Yürüme", "", 5),
    ("Vezneciler", "Beyazıt", "Yürüme", "", 5),
    ("Kadıköy", "Söğütlüçeşme", "Yürüme", "", 15),
    ("Zincirlikuyu", "Gayrettepe", "Yürüme", "", 8),
    ("Tünel", "Şişhane", "Yürüme", "", 3),
    ("Kabataş", "Kadıköy", "Vapur", "Kabataş-Kadıköy", 20),
    ("Kartal", "Büyükada", "Vapur", "Kartal-Adalar", 30),
    ("Esenyurt Meydan", "Avcılar Merkez", "Otobüs", "Esenyurt", 12),
    ("Sancaktepe", "Sultanbeyli", "Otobüs", "Sultanbeyli", 10),
    ("Osmanbey", "Nişantaşı", "Yürüme", "", 7),
    ("Nişantaşı", "Maçka", "Yürüme", "", 8),
    ("Taksim", "Cihangir", "Yürüme", "", 8),
    ("Taksim", "Harbiye", "Yürüme", "", 7),
    ("Harbiye", "Taşkışla", "Yürüme", "", 3),
    ("Şişhane", "Galata", "Yürüme", "", 5),
    ("Karaköy", "Galata", "Yürüme", "", 7),
    ("Sultanahmet", "Kumkapı", "Yürüme", "", 12),
    ("Seyrantepe", "Vadistanbul", "Yürüme", "", 5),
    ("Kadıköy", "Haydarpaşa", "Yürüme", "", 10),
    ("Moda", "Kalamış", "Yürüme", "", 15),
    ("Kasımpaşa", "Şişhane", "Yürüme", "", 12),
    ("Vezneciler", "Saraçhane", "Yürüme", "", 8),
    ("Taşkışla", "Taksim", "Yürüme", "", 5),
    ("Bakırköy", "Bakırköy İDO", "Yürüme", "", 8),
    ("Bakırköy", "İncirli", "Yürüme", "", 20),
    ("Uzunçayır", "Ünalan", "Yürüme", "", 3),
]

def main(out):
    stops, edges = [], []
    seen = set()
    def add_stop(s):
        if s not in seen:
            seen.add(s); stops.append(s)
    for vehicle, line, default, spec in LINES:
        prev = None
        for part in spec.split("|"):
            name, _, dk = part.partition(":")
            add_stop(name)
            if prev:
                edges.append((prev, name, vehicle, line, int(dk) if dk else default))
            prev = name
    for e in SINGLE:
        for s in e[:2]:
            add_stop(s)   # sadece yürüyerek ulaşılan duraklar (Nişantaşı, Cihangir...) burada eklenir
        edges.append(e)

    # Bağlılık kontrolü: her duraktan her durağa yol var mı?
    adj = defaultdict(set)
    for a, b, *_ in edges:
        adj[a].add(b); adj[b].add(a)
    q, vis = deque([stops[0]]), {stops[0]}
    while q:
        for n in adj[q.popleft()]:
            if n not in vis:
                vis.add(n); q.append(n)
    missing = [s for s in stops if s not in vis]
    if missing:
        raise SystemExit(f"Bağlı olmayan duraklar: {missing}")
    if any("," in s for s in stops):
        raise SystemExit("Durak adında virgül var")

    os.makedirs(out, exist_ok=True)
    with open(os.path.join(out, "duraklar.csv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("Ad,Sehir\n")
        for s in stops:
            f.write(f"{s},İstanbul\n")
    with open(os.path.join(out, "baglantilar.csv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("Kaynak,Hedef,Arac,Hat,SureDk\n")
        for a, b, v, l, d in edges:
            f.write(f"{a},{b},{v},{l},{d}\n")
    print(f"{len(stops)} durak, {len(edges)} bağlantı, hepsi bağlı")

main(sys.argv[1])
