// ============================================================
// RailNetworkTests.cs — resmî raylı hatların okunması ve grafa uygulanması
// İçindekiler:
//   - MetroLinesService.Parse: Metro İstanbul hat sayfası (Aralık 2026, M6) → istasyonlar ve sefer süresi
//   - RailStationsService.Parse / LineKey: İBB GeoJSON'u, inşaattaki istasyonlar alınmaz
//   - Apply: aynı adlı uzak istasyonlar ayrılır (Çarşı), yakınlar birleşir (İkitelli Sanayi),
//     Marmaray'daki durak adını korur (Kartal), süreler saniye olarak resmî ortalama
//   - Locate / OldNames: kısaltmalı ad ("Sanayi Mah."), eski ada bire bir eşleşme (Alibeyköy)
//   - StatedTripTimes: Marmaray'ın açıklanmış süresi durak aralarına mesafeyle orantılı (konum yoksa eşit) bölünür
// Konumlar İBB "Raylı Sistem İstasyon Noktaları Verisi"nden (Kasım 2026) alınmıştır.
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class RailNetworkTests
    {
        // Gerçek İBB konumları
        private static readonly StationPoint CarsiM5 = new("Çarşı", "M5", 41.0259432808, 29.0973186221);
        private static readonly StationPoint CarsiT3 = new("Çarşı", "T3", 40.9910897361, 29.025473107);
        private static readonly StationPoint IskeleT3 = new("İskele", "T3", 40.9908757898, 29.0234841795);
        private static readonly StationPoint IkitelliM3 = new("İkitelli Sanayi", "M3", 41.0724316434, 28.8023325524);
        private static readonly StationPoint IkitelliM9 = new("İkitelli Sanayi", "M9", 41.0723497502, 28.802129563);
        private static readonly StationPoint KartalM4 = new("Kartal", "M4", 40.9066447114, 29.2113837621);
        private static readonly StationPoint KartalMarmaray = new("Kartal", "Marmaray", 40.8886128832, 29.191190141);

        [Fact]
        public void Parse_ReadsStationsAndTripTimeFromLinePage()
        {
            // Metro İstanbul M6 sayfasının ilgili kısmı (HTML kodlu harflerle, sitede olduğu gibi)
            const string html = """
                <a class="point" href="javascript:void(0)">Levent</a>
                <a class="point" href="javascript:void(0)">Nispetiye</a>
                <a class="point" href="javascript:void(0)">Etiler</a>
                <a class="point" href="javascript:void(0)">Boğaziçi Ü.-Hisarüstü</a>
                <ul><li>İstasyon Sayısı: 4</li>
                <li>Sefer S&uuml;resi: 7 Dakika (Tek Y&ouml;nde)</li>
                <li>Sefer Sıklığı: 5 Dakika (Pik Saatte)</li></ul>
                """;

            var line = MetroLinesService.Parse("M6", html)!;

            Assert.Equal(new[] { "Levent", "Nispetiye", "Etiler", "Boğaziçi Ü.-Hisarüstü" }, line.Stations);
            Assert.Equal("Metro", line.Vehicle);
            Assert.Equal(7.0 / 3, line.SegmentMinutes, 3);   // 7 dk, 3 istasyon arası
        }

        [Fact]
        public void Parse_RejectsPageWhoseStationCountDiffers()
        {
            const string html = """
                <a class="point" href="#">Levent</a><a class="point" href="#">Etiler</a>
                <li>İstasyon Sayısı: 4</li><li>Sefer Süresi: 7 Dakika</li>
                """;
            Assert.Null(MetroLinesService.Parse("M6", html));
        }

        [Fact]
        public void ParseGeoJson_KeepsOnlyOperatingStations()
        {
            const string json = """
                {"type":"FeatureCollection","features":[
                 {"type":"Feature","geometry":{"type":"Point","coordinates":[29.0973186221,41.0259432808]},
                  "properties":{"ISTASYON":"Çarşı","PROJE_ADI":"M5 Üsküdar - Çekmeköy - Sultanbeyli Metro Hattı","PROJE_ASAMA":"Mevcut Hattaki İstasyon","HAT_TURU":"Metro"}},
                 {"type":"Feature","geometry":{"type":"Point","coordinates":[29.191190141,40.8886128832]},
                  "properties":{"ISTASYON":"Kartal","PROJE_ADI":"Halkalı - Gebze (Marmaray) Banliyö Hattı","PROJE_ASAMA":"Mevcut Hattaki İstasyon","HAT_TURU":"Banliyö"}},
                 {"type":"Feature","geometry":{"type":"Point","coordinates":[28.9907500553,41.0335744205]},
                  "properties":{"ISTASYON":"Kabataş","PROJE_ADI":"M7 (U2) Kabataş - Mecidiyeköy Metro Hattı","PROJE_ASAMA":"İnşaat Aşamasında","HAT_TURU":"Metro"}}]}
                """;

            var points = RailStationsService.Parse(json);

            Assert.Equal(2, points.Count);
            Assert.Equal(new StationPoint("Çarşı", "M5", 41.0259432808, 29.0973186221), points[0]);
            Assert.Equal("Marmaray", points[1].Line);
        }

        [Theory]
        [InlineData("M1A Yenikapı - Atatürk Havalimanı Metro Hattı", "M1A")]
        [InlineData("TF2 Eyüp - Pier Loti Teleferik Hattı", "TF2")]
        [InlineData("T5 Eminönü - Alibeyköy Cep Otogarı Tramvay Hattı", "T5")]
        [InlineData("Halkalı - Gebze (Marmaray) Banliyö Hattı", "Marmaray")]
        public void LineKey_ReadsLineCodeFromProjectName(string project, string expected) =>
            Assert.Equal(expected, RailStationsService.LineKey(project));

        [Fact]
        public void MetersTo_IsStraightLineDistance()
        {
            Assert.InRange(IkitelliM3.MetersTo(IkitelliM9), 15, 25);   // aynı aktarma istasyonu
            Assert.InRange(CarsiM5.MetersTo(CarsiT3), 7000, 7400);     // aynı ad, başka semt
        }

        [Fact]
        public void Apply_SeparatesSameNameStationsThatAreFarApart()
        {
            // Eski verimizde "Çarşı" M5'in durağı; Metro İstanbul T3'te de "Çarşı" var (Kadıköy, 7 km ötede)
            var g = Graph("M5", "Metro", "Çarşı", "Dudullu");
            var lines = new List<MetroLine>
            {
                new("M5", "Metro", new() { "Çarşı", "Dudullu" }, 2),
                new("T3", "Tramvay", new() { "İskele", "Çarşı" }, 2)
            };
            var dudullu = new StationPoint("Dudullu", "M5", 41.02, 29.16);

            var update = RailNetworkBuilder.Apply(g, lines, new[] { CarsiM5, CarsiT3, IskeleT3, dudullu });

            Assert.Contains(g.GetNeighbors("Çarşı"), c => c.Line == "M5");
            Assert.DoesNotContain(g.GetNeighbors("Çarşı"), c => c.Line == "T3");
            Assert.Contains(g.GetNeighbors("Çarşı (T3)"), c => c.Line == "T3" && c.To == "İskele");
            Assert.Contains("Çarşı (T3)", update.NewStops);
        }

        [Fact]
        public void Apply_JoinsSameNameStationsThatAreClose()
        {
            var g = new Graph();
            var lines = new List<MetroLine>
            {
                new("M3", "Metro", new() { "İkitelli Sanayi", "Molla Gürani" }, 2),
                new("M9", "Metro", new() { "İkitelli Sanayi", "Masko" }, 2)
            };
            var points = new[] { IkitelliM3, IkitelliM9, new("Molla Gürani", "M3", 41.07, 28.79), new StationPoint("Masko", "M9", 41.06, 28.81) };

            RailNetworkBuilder.Apply(g, lines, points);

            var lineCodes = g.GetNeighbors("İkitelli Sanayi").Select(c => c.Line).ToHashSet();
            Assert.Equal(new HashSet<string> { "M3", "M9" }, lineCodes);   // aktarma yapılabilir
        }

        [Fact]
        public void Apply_KeepsNameOnUnchangedLineWhenOfficialStationIsElsewhere()
        {
            // Eski verimiz M4 Kartal ile Marmaray Kartal'ı aynı durak saymış; İBB'ye göre aralarında 2,5 km var
            var g = Graph("M4", "Metro", "Kartal", "Yakacık");
            g.AddStop("Basak");
            g.AddConnection(new Connection { From = "Kartal", To = "Basak", Vehicle = "Marmaray", Line = "Marmaray", DurationSec = 180 });
            var lines = new List<MetroLine> { new("M4", "Metro", new() { "Kartal", "Yakacık" }, 2) };

            RailNetworkBuilder.Apply(g, lines, new[] { KartalM4, KartalMarmaray, new StationPoint("Yakacık", "M4", 40.91, 29.22) });

            Assert.Equal(new[] { "Marmaray" }, g.GetNeighbors("Kartal").Select(c => c.Line));
            Assert.Contains(g.GetNeighbors("Kartal (M4)"), c => c.Line == "M4" && c.To == "Yakacık");
        }

        [Fact]
        public void Apply_UsesOfficialAverageInSeconds()
        {
            // M4: 52 dk, 23 istasyon → 22 ara, 2,36 dk = 142 sn (dakikaya yuvarlansaydı 22 × 2 = 44 dk olurdu)
            var stations = Enumerable.Range(1, 23).Select(i => $"S{i}").ToList();
            var points = stations.Select((s, i) => new StationPoint(s, "M4", 40.9 + i * 0.01, 29.1)).ToList();
            var g = new Graph();

            RailNetworkBuilder.Apply(g, new List<MetroLine> { new("M4", "Metro", stations, 52) }, points);

            Assert.Equal(142, g.GetNeighbors("S1").Single().DurationSec);
            int total = Enumerable.Range(1, 22).Sum(i => g.GetNeighbors($"S{i}").Single(c => c.To == $"S{i + 1}").DurationSec);
            Assert.InRange(total, 52 * 60 - 11, 52 * 60 + 11);   // her arada en fazla yarım saniye yuvarlama
        }

        [Fact]
        public void Apply_DoesNothingWithoutStationLocations()
        {
            var g = Graph("M5", "Metro", "Çarşı", "Dudullu");
            var update = RailNetworkBuilder.Apply(g, new List<MetroLine> { new("M5", "Metro", new() { "Çarşı", "Yamanevler" }, 2) }, Array.Empty<StationPoint>());

            Assert.Empty(update.Lines);
            Assert.Contains(g.GetNeighbors("Çarşı"), c => c.To == "Dudullu");   // CSV'deki hat kalır
        }

        [Fact]
        public void Locate_MatchesAbbreviatedAndMisspelledNames()
        {
            var line = new MetroLine("T4", "Tramvay", new() { "Cumhuriyet Mahallesi", "Sultançiftliği" }, 2);
            var points = new[]
            {
                new StationPoint("Cumhuriyet Mah.", "T4", 41.07, 28.90),
                new StationPoint("Sultançifliği", "T4", 41.10, 28.88)   // İBB verisindeki yazım
            };

            var located = RailNetworkBuilder.Locate(line, points);

            Assert.Equal(points[0], located["Cumhuriyet Mahallesi"]);
            Assert.Equal(points[1], located["Sultançiftliği"]);
        }

        [Fact]
        public void OldNames_AreOneToOne()
        {
            // Üç resmî istasyon da eski "Alibeyköy"e benziyor: hangisi olduğu bilinmediği için hiçbirine verilmez
            var names = RailNetworkBuilder.OldNames(
                new[] { "Alibeyköy Merkez", "Alibeyköy Metro", "Topkapı-Ulubatlı", "Bahariye" },
                new[] { "Alibeyköy", "Topkapı", "Bahariye Caddesi" });

            Assert.False(names.ContainsKey("Alibeyköy Merkez"));
            Assert.False(names.ContainsKey("Alibeyköy Metro"));
            Assert.Equal("Topkapı", names["Topkapı-Ulubatlı"]);
            Assert.Equal("Bahariye Caddesi", names["Bahariye"]);
        }

        [Fact]
        public void StatedTripTimes_SplitMarmarayTimeEvenly()
        {
            // Marmaray: 43 istasyon, 42 ara; bakanlık açıklaması 108 dk → 154 sn (2 dk 34 sn)
            var g = new Graph();
            for (int i = 0; i < 43; i++)
                g.AddStop($"S{i}");
            for (int i = 0; i < 42; i++)
                g.AddConnection(new Connection { From = $"S{i}", To = $"S{i + 1}", Vehicle = "Marmaray", Line = "Marmaray", DurationSec = 180 });

            StatedTripTimes.Apply(g);

            Assert.Equal(42, g.CountLineLinks("Marmaray"));
            Assert.All(g.Stops.SelectMany(g.GetNeighbors), c => Assert.Equal(154, c.DurationSec));   // konum yok: eşit
        }

        [Fact]
        public void StatedTripTimes_SplitMarmarayTimeByDistance()
        {
            // A–B 1 birim, B–C 3 birim uzak: 108 dk → 27 ve 81 dk (iki yönde de)
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C" })
                g.AddStop(s);
            foreach (var (from, to) in new[] { ("A", "B"), ("B", "C") })   // graf ters yönü kendisi ekler
                g.AddConnection(new Connection { From = from, To = to, Vehicle = "Marmaray", Line = "Marmaray", DurationSec = 180 });
            var at = new Dictionary<string, StationPoint>
            {
                ["A"] = new("A", "Marmaray", 41.0, 29.0),
                ["B"] = new("B", "Marmaray", 41.01, 29.0),
                ["C"] = new("C", "Marmaray", 41.04, 29.0)
            };

            StatedTripTimes.Apply(g, at);

            Assert.All(g.GetNeighbors("A").Concat(g.GetNeighbors("C")), c => Assert.Equal(c.From == "A" || c.To == "A" ? 27 * 60 : 81 * 60, c.DurationSec));
            Assert.Equal(new[] { 27 * 60, 81 * 60 }, g.GetNeighbors("B").Select(c => c.DurationSec).Order());
        }

        [Fact]
        public void StatedTripTimes_M11UsesMinistrySections()
        {
            string[] names =
            {
                "Gayrettepe", "Kağıthane", "Hasdal", "Kemerburgaz", "Göktürk", "İhsaniye", "Yeni Havalimanı - 2",
                "Yeni Havalimanı - 1", "Kargo Terminali", "Taşoluk", "Arnavutköy", "Fenertepe", "Kayaşehir Merkez",
                "Olimpiyat", "Tema Park", "Halkalı"
            };
            var points = names.Select((n, i) => new StationPoint(n, "M11", 41.0 + i * 0.02, 28.8)).ToList();

            var line = StatedTripTimes.M11(points)!;

            Assert.Equal(15, line.Segments!.Count);
            Assert.Equal(57, line.Segments.Sum(), 6);                 // Gayrettepe–Halkalı 57 dk
            Assert.Equal(3, line.MinutesOf(0), 6);                    // Gayrettepe–Kağıthane 3 dk
            Assert.Equal(11.0 / 3, line.MinutesOf(1), 6);             // Kağıthane–Göktürk 11 dk, 3 ara
            Assert.Equal(30, Enumerable.Range(7, 8).Sum(line.MinutesOf), 6);   // Havalimanı–Halkalı 30 dk

            // Eski verideki "İstanbul Havalimanı" adı korunur
            var g = Graph("M11", "Metro", "Gayrettepe", "İstanbul Havalimanı");
            RailNetworkBuilder.Apply(g, new List<MetroLine> { line }, points);
            Assert.Contains(g.GetNeighbors("İstanbul Havalimanı"), c => c.Line == "M11" && c.To == "Kargo Terminali");

            // İBB'de yeni istasyon varsa kullanılmaz
            Assert.Null(StatedTripTimes.M11(points.Append(new StationPoint("Yeni", "M11", 41, 28)).ToList()));
        }

        // İki duraklı tek hat
        private static Graph Graph(string line, string vehicle, string a, string b)
        {
            var g = new Graph();
            g.AddStop(a);
            g.AddStop(b);
            g.AddConnection(new Connection { From = a, To = b, Vehicle = vehicle, Line = line, DurationSec = 120 });
            return g;
        }
    }
}
