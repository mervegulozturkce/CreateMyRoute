// ============================================================
// StatedTripTimes.cs — canlı resmî kaynağı olmayan hatların bakanlıkça açıklanmış sefer süreleri
// İçindekiler:
//   - StatedTripTime: hat, ekranda gösterilecek özet, kaynak
//   - All, Find: kullanılan süreler (Marmaray, M11); sonuç sayfasındaki not için
//   - Waits: sefer saati okunamayan hatlarda bekleme aralığı (Marmaray 8–15 dk)
//   - Apply: Marmaray süresini hattın durak aralarına mesafeyle orantılı böler (konum yoksa eşit)
//   - M11: İBB istasyonları + bakanlığın bölüm süreleriyle M11 hattı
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
