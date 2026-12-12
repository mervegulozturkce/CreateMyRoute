// ============================================================
// StatedTripTimes.cs — canlı resmî kaynağı olmayan hatların bakanlıkça açıklanmış sefer süreleri
// İçindekiler:
//   - StatedTripTime: hat, ekranda gösterilecek özet, kaynak
//   - All, Find: kullanılan süreler (Marmaray, M11); sonuç sayfasındaki not için
//   - Waits: sefer saati okunamayan hatlarda bekleme aralığı (Marmaray 8–15 dk)
//   - Hours: Marmaray'ın uç istasyonlardan ilk / son kalkış saatleri (resmî değil, haberlerden)
//   - Apply: Marmaray süresini hattın durak aralarına mesafeyle orantılı böler (konum yoksa eşit)
//   - ServiceWindows: her Marmaray bağlantısına binilebilen saat aralığı (uçtan kalkış + trenin o durağa varış süresi)
//   - M11: İBB istasyonları + bakanlığın bölüm süreleriyle M11 hattı
//   - WithStatedService: hat sayfasında işletme saati / sıklık yazmayan hatta duyurulmuş değerler (F4, M11)
//   - CsvLine: CSV'den gelen F2'ye duyurulmuş saat ve sıklık (resmî değil)
// ============================================================
// Marmaray ve M11'in sefer saatleri TCDD Taşımacılık'ın sisteminde, ama o sistem giriş istiyor; canlı okunamıyor.
// Bu yüzden Ulaştırma Bakanlığı'nın açıkladığı süreler kullanılır (kullanıcının kararı, Aralık 2026: "bakanlık verisi
// ne diyorsa o doğrudur"). Canlı değildir; ekranda bu belirtilir. Kural: durak durak süre yoksa açıklanan bölüm süresi
// bölümdeki durak aralarına İBB konumlarından kuş uçuşu mesafeyle orantılı bölünür (DistanceShare; konum yoksa eşit).
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    public record StatedTripTime(string Line, string Summary, string Source);

    public static class StatedTripTimes
    {
        public static readonly IReadOnlyList<StatedTripTime> All = new[]
        {
            new StatedTripTime("Marmaray", "Halkalı–Gebze 108 dk",
                "Ulaştırma ve Altyapı Bakanı Adil Karaismailoğlu'nun açıklaması (NTV): Gebze–Halkalı 108 dakika"),
            new StatedTripTime("M11", "Halkalı'dan Havalimanı 30, Göktürk 43, Kağıthane 54, Gayrettepe 57 dk",
                "Ulaştırma ve Altyapı Bakanı Abdulkadir Uraloğlu'nun açıklaması (Halk TV): Halkalı–İstanbul Havalimanı 30, " +
                "Halkalı–Göktürk 43, Halkalı–Kağıthane 54, Halkalı–Gayrettepe 57 dakika")
        };

        // Marmaray: 108 dk, hattın durak aralarına mesafeyle orantılı (konum yoksa eşit: 43 istasyon, 42 ara, 2 dk 34 sn)
        private const double MarmarayMinutes = 108;

        // M11 istasyonları sırasıyla (İBB "Raylı Sistem İstasyon Noktaları" adlarıyla; sıra İBB hat çizgisinden doğrulandı)
        private static readonly string[] M11Stations =
        {
            "Gayrettepe", "Kağıthane", "Hasdal", "Kemerburgaz", "Göktürk", "İhsaniye", "Yeni Havalimanı - 2",
            "Yeni Havalimanı - 1", "Kargo Terminali", "Taşoluk", "Arnavutköy", "Fenertepe", "Kayaşehir Merkez",
            "Olimpiyat", "Tema Park", "Halkalı"
        };

        // Bakanlığın açıkladığı bölümler (Halkalı'dan sürelerin farkı): bölüm sonu istasyonu ve süresi, Gayrettepe'den başlayarak
        private static readonly (string To, double Minutes)[] M11Sections =
        {
            ("Kağıthane", 57 - 54),              // 3 dk, 1 ara
            ("Göktürk", 54 - 43),                // 11 dk, 3 ara
            ("Yeni Havalimanı - 1", 43 - 30),    // 13 dk, 3 ara (İstanbul Havalimanı istasyonu)
            ("Halkalı", 30)                      // 30 dk, 8 ara
        };

        // Sefer saati okunamayan hatta durakta bekleme aralığı (dakika). Marmaray'ın resmî sitesindeki "Günlük Tren Saatleri"
        // ve "ilk ve son tren saatleri ile sefer aralıkları" sayfaları sertifika hatası veriyor (marmaray.gov.tr için
        // *.tcdd.gov.tr sertifikası), okunamıyor. Haberlerde "15 dakikada bir, Ataköy–Pendik arası 8 dakikada bir" yazıyor
        // (resmî değil). Kullanıcının kararı (Aralık 2026): ekranda "8–15 dk" yazılır, süreye ortası (11,5 dk) eklenir.
        public static readonly IReadOnlyDictionary<string, (int MinMinutes, int MaxMinutes, string Source)> Waits =
            new Dictionary<string, (int, int, string)>
            {
                ["Marmaray"] = (8, 15, "resmî değil: haberlerde \"15 dakikada bir, Ataköy–Pendik arası 8 dakikada bir\" (Milliyet); " +
                                       "Marmaray'ın resmî sitesi sertifika hatası yüzünden okunamıyor")
            };

        // Marmaray'ın uç istasyonlardan ilk ve son kalkışları (gece yarısından saniye). Resmî site okunamıyor; haberlerde
        // (Milliyet, Karar, eleman.net) Halkalı'dan Gebze'ye ilk 05:58, Gebze'den Halkalı'ya ilk 06:05; son seferler
        // 22:58 / 22:50, ama 3 Mayıs 2026'dan beri her gün 23:28 Halkalı→Gebze ve 23:20 Gebze→Halkalı ek gece seferi var
        // (BirGün, CNBCE). Bir haber ilk seferi 05:30, bir başkası son seferi 00:20 yazıyor; çoğunluğun verdiği saatler
        // kullanılır. Kullanıcının kararı (Aralık 2026): "gerçeğe çok yakın olsun"; ekranda "resmî değil" yazar.
        public const string HalkaliEnd = "Halkalı", GebzeEnd = "Gebze";
        public static readonly IReadOnlyDictionary<string, (int First, int Last)> Hours = new Dictionary<string, (int, int)>
        {
            [HalkaliEnd] = (5 * 3600 + 58 * 60, 23 * 3600 + 28 * 60),   // Halkalı'dan Gebze yönüne kalkış
            [GebzeEnd] = (6 * 3600 + 5 * 60, 23 * 3600 + 20 * 60)       // Gebze'den Halkalı yönüne kalkış
        };
        public const string HoursSource = "resmî değil: haberlerde Halkalı'dan ilk 05:58, son 23:28; Gebze'den ilk 06:05, son 23:20 " +
                                          "(Milliyet, Karar, BirGün, CNBCE); Marmaray'ın resmî sitesi sertifika hatası yüzünden okunamıyor";

        // Metro İstanbul'un hat sayfasında işletme saati / sefer sıklığı yazmayan hatlar için duyurulmuş değerler.
        // F4: Metro İstanbul'un açılış duyurusu (28 Ekim 2022): "06.00-00.00 saatleri arasında 8 dakika aralıklarla"
        // (metro.istanbul duyurusu, Moovit'te alıntısı). Sonraki duyurular yalnızca özel gün uzatması / bakım kapanışı.
        // M11: işletmecinin (TCDD) saatleri giriş isteyen sistemde. İstanbul Havalimanı'nın sitesi (istairport.com):
        // 20 dk arayla, Havalimanı→Gayrettepe 06:00–00:00, Gayrettepe→Havalimanı 06:00–00:40; Halkalı kısmı için saat
        // yok. Kullanıcının kararı (Aralık 2026): iki uçtan 06:00–00:00 arası 20 dk'da bir (resmî işletmeci değil).
        // F2 (Tünel, İETT): İETT'nin sitesinde ve GTFS'inde saat / sıklık yok. Time Out İstanbul: 5 dk'da bir, pazartesi–
        // cumartesi 07:00–22:45, pazar 07:30–22:45 (Moovit: 5–7 dk, 07:00–22:45). Kullanıcının kararı (13 Aralık 2026):
        // resmî olmadığı notuyla kullanılır. F2 CSV'deki hat olduğu için CsvLine ile tren saatleri eklenir.
        public static readonly IReadOnlyDictionary<string, MetroService> StatedServices = new Dictionary<string, MetroService>
        {
            ["F4"] = new MetroService(8 * 60, "8 dakika (Metro İstanbul açılış duyurusu, 2022)",
                Enum.GetValues<ServiceDay>().ToDictionary(d => d, _ => (6 * 3600, 24 * 3600))),
            ["M11"] = new MetroService(20 * 60, "20 dakika, 06:00–00:00 (İstanbul Havalimanı sitesi; işletmecinin saati okunamıyor, resmî değil)",
                Enum.GetValues<ServiceDay>().ToDictionary(d => d, _ => (6 * 3600, 24 * 3600))),
            ["F2"] = new MetroService(5 * 60, "5 dakika, 07:00–22:45, pazar 07:30–22:45 (Time Out / Moovit; İETT yayımlamıyor, resmî değil)",
                Enum.GetValues<ServiceDay>().ToDictionary(d => d, d => (d == ServiceDay.Sunday ? 7 * 3600 + 30 * 60 : 7 * 3600, 22 * 3600 + 45 * 60)))
        };

        public static StatedTripTime? Find(string line) => All.FirstOrDefault(t => t.Line == line);

        // locations: durakların konumları (RailUpdate.Locations); bir durağın konumu yoksa süre eşit bölünür
        public static void Apply(Graph graph, IReadOnlyDictionary<string, StationPoint>? locations = null)
        {
            // Her durak arası bir kez (iki yönden biri)
            var links = graph.Stops.SelectMany(graph.GetNeighbors)
                .Where(c => c.Line == "Marmaray" && string.CompareOrdinal(c.From, c.To) < 0)
                .DistinctBy(c => (c.From, c.To)).ToList();
            if (links.Count == 0)
                return;
            var meters = links.Select(c => locations != null && locations.TryGetValue(c.From, out var a) && locations.TryGetValue(c.To, out var b)
                ? a.MetersTo(b) : (double?)null).ToList();
            var shares = DistanceShare.Shares(meters);
            var seconds = links.Select((c, i) => (Pair: (c.From, c.To), Seconds: Connection.Seconds(MarmarayMinutes * shares[i])))
                .ToDictionary(x => x.Pair, x => x.Seconds);
            foreach (var c in graph.Stops.SelectMany(graph.GetNeighbors).Where(c => c.Line == "Marmaray"))
                c.DurationSec = seconds.TryGetValue((c.From, c.To), out int s) ? s : seconds[(c.To, c.From)];
        }

        // Marmaray üzerinde bir uçtan her durağa trenin varma süresi (saniye; hat düz olduğu için yol tektir)
        private static Dictionary<string, int> Reach(Graph graph, string start)
        {
            var reach = new Dictionary<string, int>();
            if (!graph.HasStop(start))
                return reach;
            reach[start] = 0;
            var queue = new Queue<string>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                string at = queue.Dequeue();
                foreach (var c in graph.GetNeighbors(at).Where(c => c.Line == "Marmaray" && !reach.ContainsKey(c.To)))
                {
                    reach[c.To] = reach[at] + c.DurationSec;
                    queue.Enqueue(c.To);
                }
            }
            return reach;
        }

        // Her Marmaray bağlantısına (From → To) binilebilen saat aralığı: trenin kalktığı uçtan ilk / son kalkışa, trenin
        // o uçtan From'a varma süresi eklenir (Apply'ın böldüğü süreler). Aralık gece yarısını geçebilir (Last > 86400).
        // Uç istasyonlardan biri grafta yoksa boş (saat sınırı uygulanmaz).
        public static Dictionary<(string From, string To), (int First, int Last)> ServiceWindows(Graph graph)
        {
            var windows = new Dictionary<(string, string), (int, int)>();
            var fromHalkali = Reach(graph, HalkaliEnd);
            var fromGebze = Reach(graph, GebzeEnd);
            if (!fromHalkali.ContainsKey(GebzeEnd) || !fromGebze.ContainsKey(HalkaliEnd))
                return windows;
            foreach (var c in graph.Stops.SelectMany(graph.GetNeighbors).Where(c => c.Line == "Marmaray"))
            {
                // Halkalı'dan uzaklaşan bağlantı Gebze yönündeki trendir
                bool towardGebze = fromHalkali.GetValueOrDefault(c.To) > fromHalkali.GetValueOrDefault(c.From);
                var (end, reach) = towardGebze ? (HalkaliEnd, fromHalkali) : (GebzeEnd, fromGebze);
                int travel = reach.GetValueOrDefault(c.From);
                windows[(c.From, c.To)] = (Hours[end].First + travel, Hours[end].Last + travel);
            }
            return windows;
        }

        // CSV'den gelen iki duraklı raylı hat (F2) duyurulan saat ve sıklıkla; graftaki süresiyle. Hat grafta yoksa ya da
        // ikiden çok duraklıysa null (sırası bilinmez)
        public static MetroLine? CsvLine(Graph graph, string code)
        {
            var link = graph.Stops.SelectMany(graph.GetNeighbors).FirstOrDefault(c => c.Line == code);
            if (link == null || !StatedServices.TryGetValue(code, out var service)
                || graph.Stops.SelectMany(graph.GetNeighbors).Count(c => c.Line == code) != 2)
                return null;
            return new MetroLine(code, link.Vehicle, new List<string> { link.From, link.To }, link.DurationSec / 60.0) { Service = service };
        }

        // Sayfasında işletme saati yoksa kurumun duyurusundaki saat ve sıklık (StatedServices); yoksa hat olduğu gibi
        public static MetroLine WithStatedService(MetroLine line) =>
            line.Service == null && StatedServices.TryGetValue(line.Code, out var service) ? line with { Service = service } : line;

        // M11 hattı; İBB'deki M11 istasyonları listemizle aynı değilse (yeni istasyon açılmış olabilir) null
        public static MetroLine? M11(IReadOnlyList<StationPoint> points)
        {
            var official = points.Where(p => p.Line == "M11").Select(p => p.Name).ToHashSet();
            if (!official.SetEquals(M11Stations))
                return null;

            // Bölüm süresi bölümdeki istasyon aralarına mesafeyle orantılı
            var at = points.Where(p => p.Line == "M11").GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
            var segments = new List<double>();
            int from = 0;
            foreach (var (to, minutes) in M11Sections)
            {
                int end = Array.IndexOf(M11Stations, to);
                var meters = Enumerable.Range(from, end - from)
                    .Select(i => (double?)at[M11Stations[i]].MetersTo(at[M11Stations[i + 1]])).ToList();
                segments.AddRange(DistanceShare.Shares(meters).Select(share => minutes * share));
                from = end;
            }

            return new MetroLine("M11", "Metro", M11Stations.ToList(), M11Sections.Sum(s => s.Minutes))
            {
                Segments = segments,
                KnownOldNames = new Dictionary<string, string> { ["Yeni Havalimanı - 1"] = "İstanbul Havalimanı" }
            };
        }
    }
}
