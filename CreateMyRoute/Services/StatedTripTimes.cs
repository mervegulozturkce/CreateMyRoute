// ============================================================
// StatedTripTimes.cs — canlı resmî kaynağı olmayan hatların bakanlıkça açıklanmış sefer süreleri
// İçindekiler:
//   - StatedTripTime: hat, ekranda gösterilecek özet, kaynak
//   - All, Find: kullanılan süreler (Marmaray, M11); sonuç sayfasındaki not için
//   - Waits: sefer saati okunamayan hatlarda bekleme aralığı (Marmaray 8–15 dk)
//   - Apply: Marmaray süresini hattın durak aralarına eşit böler
//   - M11: İBB istasyonları + bakanlığın bölüm süreleriyle M11 hattı
// ============================================================
// Marmaray ve M11'in sefer saatleri TCDD Taşımacılık'ın sisteminde, ama o sistem giriş istiyor; canlı okunamıyor.
// Bu yüzden Ulaştırma Bakanlığı'nın açıkladığı süreler kullanılır (kullanıcının kararı, Aralık 2026: "bakanlık verisi
// ne diyorsa o doğrudur"). Canlı değildir; ekranda bu belirtilir. Kural: durak durak süre yoksa açıklanan bölüm süresi
// bölümdeki durak aralarına eşit bölünür.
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

        // Marmaray: 108 dk, hattın bütün durak aralarına eşit (43 istasyon, 42 ara: 2 dk 34 sn)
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

        public static void Apply(Graph graph)
        {
            int segments = graph.CountLineLinks("Marmaray");
            if (segments > 0)
                graph.SetLineDuration("Marmaray", Connection.Seconds(MarmarayMinutes / segments));
        }

        // M11 hattı; İBB'deki M11 istasyonları listemizle aynı değilse (yeni istasyon açılmış olabilir) null
        public static MetroLine? M11(IReadOnlyList<StationPoint> points)
        {
            var official = points.Where(p => p.Line == "M11").Select(p => p.Name).ToHashSet();
            if (!official.SetEquals(M11Stations))
                return null;

            var segments = new List<double>();
            int from = 0;
            foreach (var (to, minutes) in M11Sections)
            {
                int end = Array.IndexOf(M11Stations, to);
                segments.AddRange(Enumerable.Repeat(minutes / (end - from), end - from));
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
