// ============================================================
// ServiceDayTests.cs — tarife günü: resmî tatiller, İETT'nin bayram tarifesi duyuruları, otobüs hatlarının günleri
// İçindekiler:
//   - HolidayService: Diyanet'in resmî tatil tablosu (yarım gün arefe, 1,5 günlük Cumhuriyet Bayramı), menüdeki sayfa adresi
//   - ServiceCalendar: otobüs (duyuru yoksa haftanın günü), vapur (tam gün tatil = pazar, arefe normal gün)
//   - IettStatusService.AnnouncedDays: gerçek İETT duyurularındaki tarife tabloları ve tek günlük cümle
//   - IettGtfsService: calendar.csv'den seferlerin günleri; BusNetworkBuilder: o gün seferi olmayan bağlantılar
//   - Graph.WithoutLinks: verilen bağlantılar çıkarılır, asıl graf bozulmaz
// ============================================================
using System.IO.Compression;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class ServiceDayTests
    {
        // Diyanet, "2026 Yılı Resmi Tatiller" tablosundan kısaltılmış (biçim sadeleştirildi, metinler aynı)
        private const string Holidays2026 = """
            <table>
            <tr><td><p><strong>TATİL GÜNÜNÜN İSMİ</strong></p></td><td>SÜRE</td><td>AY</td><td>GÜN</td></tr>
            <tr><td><p><strong>YILBAŞI</strong></p></td><td>1. GÜN</td><td><strong><span>01 OCAK</span></strong></td><td>PERŞEMBE</td></tr>
            <tr><td><strong>RAMAZAN BAYRAMI AREFESİ</strong></td><td>1/2 GÜN</td><td>19 MART</td><td>PERŞEMBE</td></tr>
            <tr><td><strong>RAMAZAN BAYRAMI</strong></td><td>1. GÜN</td><td>20 MART</td><td>CUMA</td></tr>
            <tr><td><strong>ULUSAL EGEMENLİK VE ÇOCUK BAYRAMI</strong></td><td>1 GÜN</td><td>23 NİSAN</td><td>PERŞEMBE</td></tr>
            <tr><td><strong>EMEK VE DAYANIŞMA GÜNÜ*</strong></td><td>1 GÜN</td><td>01 MAYIS</td><td>CUMA</td></tr>
            <tr><td><strong>CUMHURİYET BAYRAMI</strong></td><td>1,5 GÜN</td><td><p>28 EKİM</p><p>29 EKİM</p></td><td>ÇARŞAMBA PERŞEMBE</td></tr>
            </table>
            <table><tr><td>Property</td><td>Portland Cement</td><td>Siliceous Fly Ash</td></tr></table>
            """;

        [Fact]
        public void HolidayParse_ReadsDatesAndHalfDays()
        {
            var days = HolidayService.Parse(Holidays2026, 2026);

            Assert.Equal(7, days.Count);
            Assert.Contains(new Holiday(new DateTime(2026, 1, 1), "Yılbaşı", false), days);
            Assert.Contains(new Holiday(new DateTime(2026, 3, 19), "Ramazan Bayramı Arefesi", true), days);
            Assert.Contains(new Holiday(new DateTime(2026, 4, 23), "Ulusal Egemenlik Ve Çocuk Bayramı", false), days);   // İ harfi
            Assert.Contains(new Holiday(new DateTime(2026, 5, 1), "Emek Ve Dayanışma Günü", false), days);              // * atılır
            Assert.Contains(new Holiday(new DateTime(2026, 10, 28), "Cumhuriyet Bayramı", true), days);                  // 1,5 gün: ilki yarım
            Assert.Contains(new Holiday(new DateTime(2026, 10, 29), "Cumhuriyet Bayramı", false), days);
        }

        [Fact]
        public void FindPageUrl_ReadsMenuLink()
        {
            const string menu = "<li><a href=icerik.php?icerik=158>2026 Yılı Resmi Tatiller</a></li><li><a href=icerik.php?icerik=159>2027 Yılı Resmi Tatiller</a></li>";

            Assert.Equal("https://vakithesaplama.diyanet.gov.tr/icerik.php?icerik=159", HolidayService.FindPageUrl(menu, 2027));
            Assert.Null(HolidayService.FindPageUrl(menu, 2028));
        }

        [Fact]
        public void Ferry_FullHolidayIsSundayHalfDayIsNormal()
        {
            var holidays = HolidayService.Parse(Holidays2026, 2026);

            var holiday = ServiceCalendar.Ferry(new DateTime(2026, 4, 23), holidays);   // Perşembe
            Assert.Equal(ServiceDay.Sunday, holiday.Day);
            Assert.Equal("Ulusal Egemenlik Ve Çocuk Bayramı", holiday.Holiday);

            var eve = ServiceCalendar.Ferry(new DateTime(2026, 3, 19), holidays);       // arefe, Perşembe
            Assert.Equal(ServiceDay.Weekday, eve.Day);
            Assert.False(eve.IsSpecial);

            Assert.Equal(ServiceDay.Saturday, ServiceCalendar.Ferry(new DateTime(2026, 12, 12), holidays).Day);
        }

        [Fact]
        public void Bus_UsesAnnouncementOtherwiseWeekday()
        {
            var announced = new Dictionary<DateTime, ServiceDay>
            {
                [new DateTime(2026, 5, 25)] = ServiceDay.Saturday,   // Pazartesi, bayram öncesi
                [new DateTime(2026, 5, 24)] = ServiceDay.Sunday      // zaten pazar: özel değil
            };

            Assert.Equal(new ServiceDayInfo(ServiceDay.Saturday, Announced: true), ServiceCalendar.Bus(new DateTime(2026, 5, 25), announced));
            Assert.False(ServiceCalendar.Bus(new DateTime(2026, 5, 24), announced).IsSpecial);
            // Duyuru yoksa resmî tatil olsa da haftanın günü (kullanıcının kararı): 23 Nisan 2026 Perşembe
            Assert.Equal(ServiceDay.Weekday, ServiceCalendar.Bus(new DateTime(2026, 4, 23), announced).Day);
        }

        [Fact]
        public void AnnouncedDays_ReadsRealIettTables()
        {
            var announcements = new[]
            {
                // 3234 (17 Mart 2026): "|" ile ayrılmış satırlar
                new Announcement(3234, "Bayramda İETT'de Ulaşım Ücretsiz", new DateTime(2026, 3, 17),
                    "Ramazan Bayramı'nda (20-21-22 Mart)  kişiselleştirilmiş İstanbulkart’ınızla ücretsiz seyahat edebilirsiniz.\n\n" +
                    " Otobüs Seferleri \n\n Çalışma Günü | Sefer Tarifesi \n\n20 Mart Cuma | Cumartesi Tarifesi\n\n" +
                    "21 Mart Cumartesi | Cumartesi Tarifesi\n\n22 Mart Pazar | Pazar Tarifesi\n\n Otobüslerimizin güncel sefer saatlerini ..."),
                // 3265 (22 Mayıs 2026): iki hücreli tablo, bayram dışındaki günler de var
                new Announcement(3265, "Kurban Bayramı'nda İETT Seferleri Hakkında", new DateTime(2026, 5, 22),
                    "Kurban Bayramı’nda  (27-28-29-30 Mayıs) ...\n T ARİH \n SEFER TARİFESİ \n 23 Mayıs Cumartesi \n Cumartesi \n" +
                    " 24 Mayıs Pazar \n Pazar \n 25 Mayıs Pazartesi \n Cumartesi \n 26 Mayıs Salı \n Cumartesi \n 27 Mayıs Çarşamba \n Pazar \n"),
                // 3343 (27 Ekim 2026): bölünmez boşluklarla
                new Announcement(3343, "29 Ekim Cumhuriyet Bayramı'nda İETT Seferleri", new DateTime(2026, 10, 27),
                    "29 Ekim Cumhuriyet Bayramı’nda ... \n Otobüs Seferleri \n Çalışma Günü\n Sefer Tarifesi\n" +
                    " 29 Ekim Perşembe\n Cumartesi Tarifesi\n"),
                // 3056 (16 Mayıs 2025): tarih başlıkta, tarife cümlede
                new Announcement(3056, "19 Mayıs Atatürk'ü Anma Gençlik ve Spor Bayramı'nda İETT Seferleri Hakkında", new DateTime(2025, 5, 16),
                    "Değerli yolcularımız; ... Otobüs ve Metrobüs seferleri Cumartesi tarifesi ile çalışacaktır. Bazı hatlarımızda ...")
            };

            var days = IettStatusService.AnnouncedDays(announcements);

            Assert.Equal(ServiceDay.Saturday, days[new DateTime(2026, 3, 20)]);
            Assert.Equal(ServiceDay.Sunday, days[new DateTime(2026, 3, 22)]);
            Assert.Equal(ServiceDay.Saturday, days[new DateTime(2026, 5, 25)]);
            Assert.Equal(ServiceDay.Saturday, days[new DateTime(2026, 5, 26)]);
            Assert.Equal(ServiceDay.Sunday, days[new DateTime(2026, 5, 27)]);
            Assert.Equal(ServiceDay.Saturday, days[new DateTime(2026, 10, 29)]);
            Assert.Equal(ServiceDay.Saturday, days[new DateTime(2025, 5, 19)]);
            Assert.Equal(10, days.Count);
        }

        [Fact]
        public void AnnouncedDays_IgnoresWrongWeekdayAndUsesNextYearForJanuary()
        {
            var days = IettStatusService.AnnouncedDays(new[]
            {
                new Announcement(1, "Yılbaşında İETT Seferleri", new DateTime(2026, 12, 29),
                    "1 Ocak Cuma | Pazar Tarifesi\n2 Ocak Pazartesi | Cumartesi Tarifesi")   // 2 Ocak 2027 Cumartesi: gün adı tutmuyor
            });

            Assert.Equal(ServiceDay.Sunday, Assert.Single(days, d => d.Key == new DateTime(2027, 1, 1)).Value);
            Assert.Single(days);
        }

        [Fact]
        public void Parse_ReadsServiceDaysFromCalendar()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gtfs-test-" + Guid.NewGuid());
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "stops.csv"),
                    "stop_id;stop_code;stop_name;stop_desc;stop_lat;stop_lon;location_type;\n" +
                    "1;1;A;x;41.0;29.0;0;\n2;2;B;x;41.01;29.01;0;\n");
                File.WriteAllText(Path.Combine(folder, "routes.csv"),
                    "route_id;agency_id;route_short_name;route_long_name;route_type;route_desc;route_code\n" +
                    "7;1;11A;A-B;3;;X\n8;1;11B;A-B;3;;X\n");
                File.WriteAllText(Path.Combine(folder, "trips.csv"),
                    "trip_id;route_id;service_id;trip_headsign;direction_id\n70;7;0;X;0\n71;7;6;X;0\n80;8;7;X;0\n");
                File.WriteAllText(Path.Combine(folder, "calendar.csv"),
                    "﻿service_id;service_name;monday;tuesday;wednesday;thursday;friday;saturday;sunday;start_date;end_date\n" +
                    "0;WEEKDAYS;1;1;1;1;1;0;0;20260316;20261231\n6;SATURDAY;0;0;0;0;0;1;0;20260316;20261231\n7;SUNDAY;0;0;0;0;0;0;1;20260316;20261231\n");
                using (var zip = ZipFile.Open(Path.Combine(folder, "stop_times.zip"), ZipArchiveMode.Create))
                using (var w = new StreamWriter(zip.CreateEntry("stop_times.txt").Open()))
                    w.Write("trip_id,stop_id,stop_sequence,arrival_time,departure_time,timepoint\n" +
                            "70,1,1,08:00:00,08:00:00,1\n70,2,2,08:10:00,08:10:00,1\n" +
                            "71,1,1,09:00:00,09:00:00,1\n71,2,2,09:10:00,09:10:00,1\n" +
                            "80,1,1,10:00:00,10:00:00,1\n80,2,2,10:10:00,10:10:00,1\n");

                var data = IettGtfsService.Parse(folder, DateTime.Now);

                var weekdayAndSaturday = data.Routes.Single(r => r.Line == "11A");
                Assert.True(weekdayAndSaturday.RunsOn(ServiceDay.Weekday));
                Assert.True(weekdayAndSaturday.RunsOn(ServiceDay.Saturday));
                Assert.False(weekdayAndSaturday.RunsOn(ServiceDay.Sunday));
                Assert.Equal(new[] { ServiceDay.Sunday }, data.Routes.Single(r => r.Line == "11B").Days);
                Assert.Equal(new DateTime(2026, 12, 31), data.ValidUntil);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void Apply_ListsLinksNotRunningOnEachDay()
        {
            var g = new Graph();
            var data = new GtfsData(
                new Dictionary<string, GtfsStop>
                {
                    ["1"] = new("1", "1", "Kadıköy", 40.99, 29.02),
                    ["2"] = new("2", "2", "Altıyol", 40.988, 29.029),
                    ["3"] = new("3", "3", "Moda", 40.984, 29.025)
                },
                new List<GtfsRoute>
                {
                    // Gidiş sadece hafta içi, dönüş hafta içi + cumartesi: Kadıköy–Altıyol cumartesi de çalışıyor (iki yön tek bağlantı)
                    new("r1", "1A", "Otobüs", new() { "1", "2", "3" }, 240, 10, new HashSet<ServiceDay> { ServiceDay.Weekday }),
                    new("r2", "1A", "Otobüs", new() { "2", "1" }, 120, 10, new HashSet<ServiceDay> { ServiceDay.Weekday, ServiceDay.Saturday }),
                    new("r3", "2B", "Otobüs", new() { "1", "3" }, 300, 5)   // günü bilinmiyor: her gün
                },
                DateTime.Now);

            var update = BusNetworkBuilder.Apply(g, data, new Dictionary<string, StationPoint>());

            Assert.Empty(update.NotRunning[ServiceDay.Weekday]);
            Assert.Equal(new HashSet<(string, string, string)> { ("1A", "Altıyol", "Moda"), ("1A", "Moda", "Altıyol") },
                         update.NotRunning[ServiceDay.Saturday]);
            Assert.Contains(("1A", "Kadıköy", "Altıyol"), update.NotRunning[ServiceDay.Sunday]);
            Assert.DoesNotContain(update.NotRunning[ServiceDay.Sunday], l => l.Line == "2B");
        }

        [Fact]
        public void WithoutLinks_RemovesOnlyGivenLinksAndKeepsOriginal()
        {
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Otobüs", Line = "1", DurationSec = 60 });
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Otobüs", Line = "2", DurationSec = 60 });
            g.AddConnection(new Connection { From = "B", To = "C", Vehicle = "Otobüs", Line = "1", DurationSec = 60 });

            var sunday = g.WithoutLinks(new HashSet<(string, string, string)> { ("1", "A", "B"), ("1", "B", "A") });

            Assert.DoesNotContain(sunday.GetNeighbors("A"), c => c.Line == "1");
            Assert.Contains(sunday.GetNeighbors("A"), c => c.Line == "2");
            Assert.Contains(sunday.GetNeighbors("B"), c => c.Line == "1" && c.To == "C");
            Assert.Equal(2, sunday.ConnectionCount);
            Assert.Equal(3, g.ConnectionCount);
            Assert.Contains(g.GetNeighbors("A"), c => c.Line == "1");   // asıl graf bozulmadı
            Assert.Same(g, g.WithoutLinks(new HashSet<(string, string, string)>()));
        }
    }
}
