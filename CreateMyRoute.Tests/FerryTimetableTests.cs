// ============================================================
// FerryTimetableTests.cs — Şehir Hatları tarifesi ve vapur hatlarının grafa uygulanması
// İçindekiler:
//   - ParsePage: hat adı, iskele arası süre = seferlerin saat farkının ortancası; "-" atlanan iskele (doğrudan sefer),
//     parantezli saat kullanılmaz; iki iskeleli tablodan süre çıkmaz; gece seferi alınmaz
//   - Days / Pier / Time: gün başlığı, iskele adı, saat yazımları
//   - NotRunningOn: o gün seferi olmayan hat
//   - FerryNetworkBuilder.Apply: eski hatlar silinir, süresi olmayan iki iskeleli eski hat kalır,
//     aynı adlı uzak istasyondan iskele ayrılır
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class FerryTimetableTests
    {
        // Gerçek sayfadan kısaltılmış (sehirhatlari.istanbul, Kadıköy - Karaköy - Eminönü, Aralık 2026)
        private const string ThreePiers = """
            <title>Kadıköy - Karaköy - Eminönü Seferi | İstanbul İçi Hatlar | Şehir Hatları</title>
            <table class="table"><tbody>
            <tr><td class="table-head" colspan="3"><p><strong>HER G&Uuml;N</strong></p><p>* C.TESİ,PAZAR VE RESMİ TATİL G&Uuml;NLERİ YAPILMAZ</p></td></tr>
            <tr class="table-head-text"><td><strong>Kadık&ouml;y</strong></td><td><strong>Karak&ouml;y</strong></td><td><strong>Emin&ouml;n&uuml;</strong></td></tr>
            <tr class="voyage-off"><td>Kalkış</td><td>Kalkış</td><td>Varış</td></tr>
            <tr class="hours-tr"><td><span>06:10 *</span></td><td><span>06:35 *</span></td><td><span>-</span></td></tr>
            <tr class="hours-tr"><td><span>07:00</span></td><td><span>07:20</span></td><td><span>07:25</span></td></tr>
            <tr class="hours-tr"><td><span>07:20</span></td><td><span>07:40</span></td><td><span>07:45</span></td></tr>
            <tr class="hours-tr"><td><span>23:50</span></td><td><span>00:10</span></td><td><span>00:15</span></td></tr>
            </tbody></table>
            """;

        // Gerçek sayfadan (Bostancı - Moda - Karaköy - Kabataş): atlanan iskele ve parantezli saatler
        private const string SkippedPier = """
            <title>Bostancı - Moda - Karaköy - Kabataş Hattı | İstanbul İçi Hatlar</title>
            <table><tbody>
            <tr><td class="table-head" colspan="4">Hafta İçi</td></tr>
            <tr class="table-head-text"><th>Bostancı</th><th>Moda</th><th>Karaköy</th><th>Kabataş</th></tr>
            <tr><td>Kalkış</td><td>Varış</td></tr>
            <tr><td>06:50</td><td>07:20</td><td>07:50</td><td>08:00</td></tr>
            <tr><td>07:55</td><td>-</td><td>08:45</td><td>08:55</td></tr>
            <tr><td>18:35</td><td>-</td><td>(19:35)</td><td>(19:20)</td></tr>
            </tbody></table>
            """;

        // İki iskeleli hat: sadece kalkış saatleri (Kadıköy - Kabataş); bazı satırlarda </tr> yok
        private const string TwoPiers = """
            <title>Kadıköy - Kabataş Seferi | İstanbul İçi Hatlar</title>
            <table><tbody>
            <tr><td class="table-head" colspan="16"><b>Cumartesi Günleri</b></td></tr>
            <tr class="table-head-text"><th><strong>Kadık&ouml;y</strong></th></tr>
            <tr class="voyage-off"><td>Kalkış</td></tr>
            <tr class="hours-tr"><td><span>07:40</span></td>
            <tr class="hours-tr"><td><span>08:10</span></td>
            </tbody></table>
            """;

        private const string NightOnly = """
            <title>Kadıköy - Karaköy - Beşiktaş Seferi | İç Hatlar</title>
            <table><tbody>
            <tr><td class="table-head" colspan="3">CUMA'YI CUMARTESİ'YE VE CUMARTESİ'Yİ PAZAR'A BAĞLAYAN GECELER</td></tr>
            <tr class="table-head-text"><td>Kadıköy</td><td>Karaköy</td><td>Beşiktaş</td></tr>
            <tr><td>01:00</td><td>01:20</td><td>01:35</td></tr>
            </tbody></table>
            """;

        [Fact]
        public void ParsePage_SegmentTimeIsMedianOfTrips()
        {
            var line = FerryTimetableService.ParsePage(ThreePiers, "yedek")!;

            Assert.Equal("Kadıköy-Karaköy-Eminönü", line.Name);
            Assert.Equal(Enum.GetValues<ServiceDay>(), line.Days.Order());
            var segments = line.Segments.ToDictionary(s => (s.From, s.To));
            Assert.Equal(20 * 60, segments[("Kadıköy", "Karaköy")].Seconds);   // 25, 20, 20, 20 → ortanca 20
            Assert.Equal(4, segments[("Kadıköy", "Karaköy")].Trips);
            Assert.Equal(5 * 60, segments[("Karaköy", "Eminönü")].Seconds);    // "-" olan sefer sayılmaz; gece yarısını geçen sayılır
            Assert.Equal(3, segments[("Karaköy", "Eminönü")].Trips);
            Assert.Equal(2, segments.Count);
        }

        [Fact]
        public void ParsePage_SkippedPierIsDirectTripParenthesesIgnored()
        {
            var line = FerryTimetableService.ParsePage(SkippedPier, "yedek")!;

            var segments = line.Segments.ToDictionary(s => (s.From, s.To), s => s.Seconds / 60);
            Assert.Equal(50, segments[("Bostancı", "Karaköy")]);   // Moda'ya uğramayan sefer
            Assert.Equal(30, segments[("Bostancı", "Moda")]);
            Assert.Equal(10, segments[("Karaköy", "Kabataş")]);    // 10, 10; parantezli satır alınmaz
            Assert.Equal(2, line.Segments.Single(s => s.From == "Karaköy").Trips);
            Assert.DoesNotContain(line.Segments, s => s.From == "Bostancı" && s.To == "Kabataş");
            Assert.Equal(new[] { ServiceDay.Weekday }, line.Days);
        }

        [Fact]
        public void ParsePage_TwoPierTableHasDaysButNoSegments()
        {
            var line = FerryTimetableService.ParsePage(TwoPiers, "yedek")!;

            Assert.Equal("Kadıköy-Kabataş", line.Name);
            Assert.Empty(line.Segments);
            Assert.Equal(new[] { ServiceDay.Saturday }, line.Days);
            // Kalkış saatleri okunur; varış iskelesi hat adındaki öbür iskele (süre yok)
            Assert.Equal(new[] { 7 * 3600 + 40 * 60, 8 * 3600 + 10 * 60 }, line.Departures!.Select(d => d.Seconds));
            Assert.All(line.Departures!, d => Assert.Equal(("Kadıköy", "Kabataş"), (d.From, d.To)));
        }

        [Fact]
        public void Apply_TwoPierLineGetsOfficialDeparturesWithOldDuration()
        {
            var g = new Graph();
            foreach (var s in new[] { "Kadıköy", "Beşiktaş", "Karaköy", "Üsküdar", "Aşiyan" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Kadıköy", To = "Beşiktaş", Vehicle = "Vapur", Line = "Kadıköy-Beşiktaş", DurationSec = 1200 });
            var all = Enum.GetValues<ServiceDay>().ToHashSet();
            var timetable = new FerryTimetable(new List<FerryLine>
            {
                // Kadıköy ve Beşiktaş'a birlikte uğrayan resmî hat var: eski kural tek başına bu hattı silerdi
                new("Kadıköy-Karaköy-Beşiktaş", all, new() { new("Kadıköy", "Karaköy", 1200, 5), new("Karaköy", "Beşiktaş", 900, 5) }),
                new("Kadıköy-Beşiktaş", all, new(), new()
                {
                    new("Kadıköy", "Beşiktaş", all, 10 * 3600 + 15 * 60), new("Beşiktaş", "Kadıköy", all, 10 * 3600 + 45 * 60)
                }),
                new("Üsküdar-Aşiyan", all, new(), new() { new("Üsküdar", "Aşiyan", all, 9 * 3600) })   // eski süresi yok
            }, DateTime.Now);

            var update = FerryNetworkBuilder.Apply(g, timetable, new List<StationPoint>(), new Dictionary<string, StationPoint>());

            var ferries = g.Stops.SelectMany(g.GetNeighbors).Where(c => c.Line == "Kadıköy-Beşiktaş").ToList();
            Assert.Equal(1200, ferries.Single(c => c.From == "Kadıköy").DurationSec);   // eski (elle yazılmış) süre
            Assert.Equal(1200, ferries.Single(c => c.From == "Beşiktaş").DurationSec);
            Assert.Contains("Kadıköy-Beşiktaş", update.Kept);                           // ekranda "doğrulanmadı"
            Assert.Equal(new[] { "Üsküdar-Aşiyan" }, update.NoDuration);
            Assert.Equal(10 * 3600 + 15 * 60, update.Departures[ServiceDay.Weekday].Next("Kadıköy-Beşiktaş", "Kadıköy", "Beşiktaş", 10 * 3600));
            Assert.DoesNotContain(g.Stops.SelectMany(g.GetNeighbors), c => c.Line == "Üsküdar-Aşiyan");
        }

        [Fact]
        public void ParsePage_NightOnlyLineIsSkipped()
        {
            Assert.Null(FerryTimetableService.ParsePage(NightOnly, "yedek"));
        }

        [Theory]
        [InlineData("Her gün * Pazar ve Resmi Tatil Günleri Yapılmaz", "Weekday,Saturday,Sunday")]
        [InlineData("Hergün", "Weekday,Saturday,Sunday")]
        [InlineData("Hafta İçi ve Cumartesi Günleri *CUMARTESİ günleri yapılmaz.", "Weekday,Saturday")]
        [InlineData("Sadece Hafta İçi Cumartesi Pazar ve Resmi Tatil günleri yapılmaz.", "Weekday")]
        [InlineData("Haftaiçi", "Weekday")]
        [InlineData("Cumartesi, Pazar ve Tatil Günleri", "Saturday,Sunday")]
        [InlineData("Sadece Pazar ve Resmi Tatil Günleri", "Sunday")]
        [InlineData("Pazar ve Resmi Tatil Günü", "Sunday")]
        public void Days_ReadsHeader(string header, string expected)
        {
            var days = FerryTimetableService.Days(header)!;

            Assert.Equal(expected, string.Join(",", days.Order()));
        }

        [Fact]
        public void Days_NightIsEmptyUnknownIsNull()
        {
            Assert.Empty(FerryTimetableService.Days("CUMA'YI CUMARTESİ'YE BAĞLAYAN GECELER")!);
            Assert.Null(FerryTimetableService.Days("Kadıköy"));
        }

        [Theory]
        [InlineData("KANLICA", "Kanlıca")]
        [InlineData("Eminönü (K)", "Eminönü")]
        [InlineData("Kadıköy(Eski)", "Kadıköy")]
        [InlineData("A.Hisarı", "Anadolu Hisarı")]
        [InlineData("Rumelikavağı", "Rumeli Kavağı")]
        public void Pier_NormalizesName(string raw, string expected)
        {
            Assert.Equal(expected, FerryTimetableService.Pier(raw));
        }

        [Theory]
        [InlineData("07:20", 7, 20)]
        [InlineData("7:20 *", 7, 20)]
        [InlineData("18.10", 18, 10)]
        public void Time_ReadsClock(string cell, int hour, int minute)
        {
            Assert.Equal(new TimeSpan(hour, minute, 0), FerryTimetableService.Time(cell));
        }

        [Theory]
        [InlineData("-")]
        [InlineData("(08:15)")]
        public void Time_DashAndParenthesesAreNull(string cell)
        {
            Assert.Null(FerryTimetableService.Time(cell));
        }

        [Fact]
        public void NotRunningOn_LinesWithoutTodaysDay()
        {
            var timetable = new FerryTimetable(new List<FerryLine>
            {
                new("Bebek-Emirgan", new HashSet<ServiceDay> { ServiceDay.Sunday }, new()),
                new("Kadıköy-Karaköy-Eminönü", Enum.GetValues<ServiceDay>().ToHashSet(), new())
            }, DateTime.Now);

            Assert.Equal(new[] { "Bebek-Emirgan" }, timetable.NotRunningOn(ServiceCalendar.Normal(new DateTime(2026, 12, 12))));   // cumartesi
            Assert.Empty(timetable.NotRunningOn(ServiceCalendar.Normal(new DateTime(2026, 12, 13))));                            // pazar
            // 29 Ekim 2026 Perşembe resmî tatil: pazar tarifesi, Bebek-Emirgan çalışıyor
            var holidays = new List<Holiday> { new(new DateTime(2026, 10, 28), "Cumhuriyet Bayramı", true), new(new DateTime(2026, 10, 29), "Cumhuriyet Bayramı", false) };
            Assert.Empty(timetable.NotRunningOn(ServiceCalendar.Ferry(new DateTime(2026, 10, 29), holidays).Day));
            // Arefe (yarım gün) normal gün: Çarşamba, hafta içi
            Assert.Equal(new[] { "Bebek-Emirgan" }, timetable.NotRunningOn(ServiceCalendar.Ferry(new DateTime(2026, 10, 28), holidays).Day));
        }

        [Fact]
        public void Apply_ReplacesOldLinesKeepsUnservedTwoPierLineSeparatesFarPier()
        {
            var g = new Graph();
            foreach (var s in new[] { "Kadıköy", "Karaköy", "Üsküdar", "Kartal", "Büyükada", "Bostancı" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Üsküdar", To = "Karaköy", Vehicle = "Vapur", Line = "Haliç", DurationSec = 900 });
            g.AddConnection(new Connection { From = "Karaköy", To = "Kadıköy", Vehicle = "Vapur", Line = "Haliç", DurationSec = 600 });
            g.AddConnection(new Connection { From = "Kadıköy", To = "Karaköy", Vehicle = "Vapur", Line = "Kadıköy-Karaköy", DurationSec = 1200 });
            g.AddConnection(new Connection { From = "Kartal", To = "Büyükada", Vehicle = "Vapur", Line = "Kartal-Adalar", DurationSec = 1800 });
            var timetable = new FerryTimetable(new List<FerryLine>
            {
                new("Kadıköy-Karaköy-Eminönü", Enum.GetValues<ServiceDay>().ToHashSet(), new()
                {
                    new("Kadıköy", "Karaköy", 1200, 40), new("Karaköy", "Kadıköy", 1260, 40), new("Karaköy", "Eminönü", 300, 40)
                }),
                new("Bostancı-Adalar", Enum.GetValues<ServiceDay>().ToHashSet(), new() { new("Bostancı", "Büyükada", 2100, 7) })
            }, DateTime.Now);
            var piers = new List<StationPoint> { new("Bostancı", "Vapur", 40.9520, 29.0930) };
            var stations = new Dictionary<string, StationPoint> { ["Bostancı"] = new("Bostancı", "Marmaray", 40.9600, 29.1000) };   // ~1 km

            var update = FerryNetworkBuilder.Apply(g, timetable, piers, stations);

            Assert.Equal(new[] { "Kartal-Adalar" }, update.Kept);                     // Kartal'a uğrayan resmî hat yok
            Assert.Equal(new[] { "Bostancı İskelesi" }, update.Renamed);
            Assert.Contains("Eminönü", update.NewPiers);
            var ferries = g.Stops.SelectMany(g.GetNeighbors).Where(c => c.Vehicle == "Vapur").ToList();
            Assert.DoesNotContain(ferries, c => c.Line is "Haliç" or "Kadıköy-Karaköy");   // eski hatlar silindi
            Assert.Equal(1260, ferries.Single(c => c.From == "Karaköy" && c.To == "Kadıköy").DurationSec);   // yönler ayrı
            Assert.Contains(ferries, c => c.From == "Bostancı İskelesi" && c.To == "Büyükada" && c.Line == "Bostancı-Adalar");
            Assert.Empty(g.GetNeighbors("Bostancı"));                                  // istasyon iskeleyle birleşmedi
            Assert.Equal(1800, ferries.Single(c => c.Line == "Kartal-Adalar" && c.From == "Kartal").DurationSec);
        }
    }
}
