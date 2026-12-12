// ============================================================
// BusNetworkTests.cs — İETT GTFS verisinin okunması ve otobüs ağının grafa uygulanması
// İçindekiler:
//   - Coordinate / FixMojibake / TitleCase / VehicleOf: İETT dosyalarındaki bozukluklar (Aralık 2026 verisinden örnekler)
//   - Parse: küçük bir GTFS klasöründen hat, durak dizisi ve ortalama sefer süresi
//   - Places / StopNames: yolun iki yakası tek durak, uzak aynı adlı duraklar kodla ayrılır, istasyona yakın durak birleşir
//   - Apply: eski otobüs hatları silinir, süreler ortalama, durak konumları; raylı hatla aynı kodlu otobüs ayrı adla
// ============================================================
using System.IO.Compression;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class BusNetworkTests
    {
        // Okunmuş veri diske yazılıp okununca aynı kalır (tarife günleri dahil: IReadOnlySet JSON'dan kendiliğinden okunmuyordu)
        [Fact]
        public void ParsedGtfs_RoundTripsThroughJson()
        {
            var weekday = new HashSet<ServiceDay> { ServiceDay.Weekday };
            var data = new GtfsData(
                new Dictionary<string, GtfsStop> { ["1"] = new("1", "100", "Kadıköy", 40.99, 29.02), ["2"] = new("2", "200", "Moda", null, null) },
                new List<GtfsRoute> { new("R", "14Y", "Otobüs", new List<string> { "1", "2" }, 600, 2, weekday,
                                          new List<GtfsTrip> { new(7 * 3600, 540, weekday), new(25 * 3600, 480, null) }) },
                new DateTime(2026, 12, 11), new DateTime(2026, 12, 31));
            var options = new System.Text.Json.JsonSerializerOptions { Converters = { new DaysConverter() } };

            var back = System.Text.Json.JsonSerializer.Deserialize<ParsedGtfs>(
                System.Text.Json.JsonSerializer.Serialize(new ParsedGtfs(1, new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc), data), options), options)!;

            var route = back.Data.Routes.Single();
            Assert.Equal(new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc), back.Source);
            Assert.Equal(new[] { "1", "2" }, route.StopIds);
            Assert.True(route.RunsOn(ServiceDay.Weekday));
            Assert.False(route.RunsOn(ServiceDay.Sunday));
            Assert.Equal((25 * 3600, 480), (route.Schedule![1].Start, route.Schedule[1].Seconds));
            Assert.Null(route.Schedule[1].Days);
            Assert.Null(back.Data.Stops["2"].Lat);
            Assert.Equal("Kadıköy", back.Data.Stops["1"].Name);
            Assert.Equal(new DateTime(2026, 12, 31), back.Data.ValidUntil);
        }

        [Theory]
        [InlineData("410.191.700.005.564", 41.01917)]          // Excel'de bozulmuş
        [InlineData("41.010.675.000.555", 41.01068)]
        [InlineData("41.00506785536913:17 17.03.20268", 41.00507)]
        [InlineData("286.843.529.999.755", 28.68435)]
        public void Coordinate_RepairsExcelMangledNumbers(string text, double expected) =>
            Assert.Equal(expected, IettGtfsService.Coordinate(text, 27.9, 41.7)!.Value, 4);

        [Theory]
        [InlineData("4,12E+14")]          // Excel bilimsel gösterime çevirmiş: geri getirilemez
        [InlineData("direction: GİDİŞ")]
        public void Coordinate_IsNullWhenUnrecoverable(string text) =>
            Assert.Null(IettGtfsService.Coordinate(text, 40.7, 41.7));

        [Theory]
        [InlineData("KADIKÃ–Y - KÄ°RAZLITEPE", "KADIKÖY - KİRAZLITEPE")]
        [InlineData("11Ã‡B", "11ÇB")]
        [InlineData("500T", "500T")]                     // bozuk değilse aynen
        public void FixMojibake_RestoresTurkishLetters(string text, string expected) =>
            Assert.Equal(expected, IettGtfsService.FixMojibake(text));

        // AVR / AND: bir kodda birçok ayrı güzergâh; her biri kendi adını alır, gidiş ve dönüş aynı ad
        [Fact]
        public void LineName_GenericCodesGetTheirRoute()
        {
            Assert.Equal("AVR1 (Bakırköy Adliyesi – Mahmutbey)", IettGtfsService.LineName("AVR1", "BAKIRKÖY ADLİYESİ - MAHMUTBEY"));
            Assert.Equal("AVR1 (Bakırköy Adliyesi – Mahmutbey)", IettGtfsService.LineName("AVR1", "MAHMUTBEY - BAKIRKÖY ADLİYESİ"));
            Assert.Equal("AND2Y (Aydos – Kartal)", IettGtfsService.LineName("AND2Y", "KARTAL - AYDOS"));
            Assert.Equal("AVR1", IettGtfsService.LineName("AVR1", ""));
            // durak adında tire: uçlar dönüş güzergâhının adından bulunur, durağın adı olduğu gibi kalır
            var siblings = new HashSet<string>
            {
                IettGtfsService.RouteName("GÖNÜL SOK - ŞEHİT BAYRAM AKSU - ANADOLU ADALET SARAYI"),
                IettGtfsService.RouteName("ANADOLU ADALET SARAYI - GÖNÜL SOK - ŞEHİT BAYRAM AKSU")
            };
            Assert.Equal("AND2Y (Anadolu Adalet Sarayı – Gönül Sok - Şehit Bayram Aksu)",
                IettGtfsService.LineName("AND2Y", "GÖNÜL SOK - ŞEHİT BAYRAM AKSU - ANADOLU ADALET SARAYI", siblings));
            Assert.Equal("AND2Y (Anadolu Adalet Sarayı – Gönül Sok - Şehit Bayram Aksu)",
                IettGtfsService.LineName("AND2Y", "ANADOLU ADALET SARAYI - GÖNÜL SOK - ŞEHİT BAYRAM AKSU", siblings));
            // dönüşü yoksa İETT'nin durak adlarından: "Trabzon Caddesi - Şehit Polis Hacı Duman" tek durak
            var stopNames = new HashSet<string> { IettGtfsService.StopKey("TRABZON CADDESİ - ŞEHİT POLİS HACI DUMAN"), IettGtfsService.StopKey("TRABZON CADDESİ") };
            Assert.Equal("AND2Y (Anadolu Adalet Sarayı – Trabzon Caddesi - Şehit Polis Hacı Duman)",
                IettGtfsService.LineName("AND2Y", "ANADOLU ADALET SARAYI - TRABZON CADDESİ - ŞEHİT POLİS HACI DUMAN", siblings, stopNames));
            // ikisinden de bulunamazsa ad olduğu gibi
            Assert.Equal("AND2Y (Kartal - Yakacık - Aydos)", IettGtfsService.LineName("AND2Y", "KARTAL - YAKACIK - AYDOS", siblings, stopNames));
            Assert.Equal("500T", IettGtfsService.LineName("500T", "TUZLA - CEVİZLİBAĞ"));      // normal hat aynen
            Assert.Equal("AVR1", IettGtfsService.Code("AVR1 (Bakırköy Adliyesi – Mahmutbey)"));
            Assert.Equal("Otobüs", IettGtfsService.VehicleOf(IettGtfsService.Code("M5 (İETT)")));
        }

        [Fact]
        public void TitleCase_UsesTurkishRules() =>
            Assert.Equal("Rıfat Ilgaz Caddesi", IettGtfsService.TitleCase("RIFAT  ILGAZ CADDESİ "));

        [Theory]
        [InlineData("34", "Metrobüs")]
        [InlineData("34BZ", "Metrobüs")]
        [InlineData("34A", "Metrobüs")]
        [InlineData("500T", "Otobüs")]
        [InlineData("345", "Otobüs")]
        public void VehicleOf_DetectsMetrobus(string line, string vehicle) =>
            Assert.Equal(vehicle, IettGtfsService.VehicleOf(line));

        [Fact]
        public void Parse_AveragesTripTimesOfEachRoute()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gtfs-test-" + Guid.NewGuid());
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "stops.csv"),
                    "﻿stop_id;stop_code;stop_name;stop_desc;stop_lat;stop_lon;location_type;\n" +
                    "1;100001;KADIKÖY;direction: X;409.900.000.000.000;290.200.000.000.000;0;\n" +
                    "2;100002;ALTIYOL;direction: X;409.880.000.000.000;290.290.000.000.000;0;\n" +
                    "3;100003;KOŞUYOLU;direction: X;410.050.000.000.000;290.350.000.000.000;0;\n");
                File.WriteAllText(Path.Combine(folder, "routes.csv"),
                    "﻿route_id;agency_id;route_short_name;route_long_name;route_type;route_desc;route_code\n" +
                    "7;1;11Ã‡B;KADIKÃ–Y - KOÅžUYOLU;3;;X\n");
                File.WriteAllText(Path.Combine(folder, "trips.csv"),
                    "﻿trip_id;route_id;service_id;trip_headsign;direction_id\n70;7;1;X;0\n71;7;1;X;0\n");
                using (var zip = ZipFile.Open(Path.Combine(folder, "stop_times.zip"), ZipArchiveMode.Create))
                using (var w = new StreamWriter(zip.CreateEntry("stop_times.txt").Open()))
                    w.Write("trip_id,stop_id,stop_sequence,arrival_time,departure_time,timepoint\n" +
                            "70,1,1,08:00:00,08:00:00,1\n70,2,2,,,0\n70,3,3,08:10:00,08:10:00,1\n" +   // 10 dk
                            "71,1,1,09:00:00,09:00:00,1\n71,2,2,,,0\n71,3,3,09:14:00,09:14:00,1\n");   // 14 dk

                var data = IettGtfsService.Parse(folder, DateTime.Now);

                var route = Assert.Single(data.Routes);
                Assert.Equal("11ÇB", route.Line);
                Assert.Equal(new[] { "1", "2", "3" }, route.StopIds);
                Assert.Equal(12 * 60, route.TripSeconds);      // (10 + 14) / 2 dk
                Assert.Equal(6 * 60, route.SegmentSeconds);    // 2 durak arası
                Assert.Equal("Kadıköy", data.Stops["1"].Name);
                Assert.Equal(40.99, data.Stops["1"].Lat!.Value, 4);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void Places_JoinsBothSidesOfRoadButNotFarStops()
        {
            var stops = new[]
            {
                new GtfsStop("a", "100011", "Uzunyayla", 41.01045, 28.68863),    // gerçek İETT konumları: yolun iki yakası
                new GtfsStop("b", "100012", "Uzunyayla", 41.01068, 28.68875),
                new GtfsStop("c", "200001", "Atatürk Caddesi", 40.99, 29.03),
                new GtfsStop("d", "300001", "Atatürk Caddesi", 41.07, 28.80)    // aynı ad, başka ilçe
            };

            var places = BusNetworkBuilder.Places(stops);

            Assert.Equal(3, places.Count);
            Assert.Contains(places, p => p.Count == 2 && p.All(s => s.Name == "Uzunyayla"));
        }

        [Fact]
        public void Places_DoesNotChainAlongRoad()
        {
            // Yol boyunca 300 m arayla üç "Minibüs Durağı": A–B, B–C yakın ama A–C 600 m → tek durak olmaz
            var stops = new[]
            {
                new GtfsStop("a", "1", "Minibüs Durağı", 41.0, 29.0),
                new GtfsStop("b", "2", "Minibüs Durağı", 41.0027, 29.0),
                new GtfsStop("c", "3", "Minibüs Durağı", 41.0054, 29.0)
            };

            var places = BusNetworkBuilder.Places(stops);

            Assert.Equal(2, places.Count);
            Assert.All(places, p => Assert.True(p.Count == 1 || p.Select(s => s.Id).SequenceEqual(new[] { "a", "b" })));
        }

        [Fact]
        public void Places_KeepsStopsOfTheSameTripApart()
        {
            // Aynı caddede arka arkaya iki "Turgut Özal Bulvarı" (120 m) ve karşı yöndeki eşi (yolun öbür yakası, 15 m)
            var first = new GtfsStop("a", "1", "Turgut Özal Bulvarı", 41.0720, 28.2565);
            var next = new GtfsStop("b", "2", "Turgut Özal Bulvarı", 41.0718, 28.2579);
            var opposite = new GtfsStop("c", "3", "Turgut Özal Bulvarı", 41.0719, 28.25652);
            // Ring hat: first → next → ... → opposite (karşı yaka aynı seferde ama art arda değil)
            var other = new GtfsStop("x", "9", "Başka Durak", 41.08, 28.27);
            var trips = new List<IReadOnlyList<GtfsStop>> { new[] { first, next, other, opposite } };

            var places = BusNetworkBuilder.Places(new[] { first, next, opposite }, trips);

            Assert.Equal(2, places.Count);
            Assert.Contains(places, p => p.Select(s => s.Id).Order().SequenceEqual(new[] { "a", "c" }));   // yolun iki yakası
            Assert.Contains(places, p => p.Count == 1 && p[0].Id == "b");                                           // sonraki durak ayrı
        }

        [Fact]
        public void StopNames_JoinsNearStationAndSeparatesSameNameElsewhere()
        {
            var g = new Graph();
            g.AddStop("İkitelli Sanayi");
            g.AddStop("Eminönü");   // vapur iskelesi, konumu bilinmiyor
            var locations = new Dictionary<string, StationPoint>
            {
                ["İkitelli Sanayi"] = new("İkitelli Sanayi", "M3", 41.0724316434, 28.8023325524)
            };
            var places = BusNetworkBuilder.Places(new[]
            {
                new GtfsStop("1", "1", "İkitelli Sanayi", 41.0730, 28.8030),   // istasyona ~90 m
                new GtfsStop("2", "2", "Eminönü", 41.017, 28.973),
                new GtfsStop("3", "3", "Atatürk Caddesi", 40.99, 29.03),
                new GtfsStop("4", "4", "Atatürk Caddesi", 41.07, 28.80)
            });

            var names = BusNetworkBuilder.StopNames(places, g, locations);

            Assert.Equal("İkitelli Sanayi", names["1"]);         // aktarma
            Assert.Equal("Eminönü", names["2"]);                 // tek yerde: iskeleyle aynı ad
            Assert.Equal("Atatürk Caddesi (3)", names["3"]);     // şehirde iki yerde: durak koduyla
            Assert.Equal("Atatürk Caddesi (4)", names["4"]);
        }

        [Fact]
        public void Apply_ReplacesOldBusLinesWithIettLines()
        {
            var g = new Graph();
            foreach (var s in new[] { "Kadıköy", "Altıyol", "Eski Durak", "Bostancı" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Kadıköy", To = "Eski Durak", Vehicle = "Otobüs", Line = "4", DurationSec = 300 });
            g.AddConnection(new Connection { From = "Kadıköy", To = "Bostancı", Vehicle = "Dolmuş", Line = "Kadıköy-Bostancı", DurationSec = 900 });

            var data = new GtfsData(
                new Dictionary<string, GtfsStop>
                {
                    ["1"] = new("1", "1", "Kadıköy", 40.99, 29.02),
                    ["2"] = new("2", "2", "Altıyol", 40.988, 29.029),
                    ["3"] = new("3", "3", "Moda", 40.984, 29.025)
                },
                new List<GtfsRoute>
                {
                    new("r1", "11ÇB", "Otobüs", new() { "1", "2", "3" }, 240, 10),   // 787 m + 557 m: 141 + 99 sn
                    new("r2", "34", "Metrobüs", new() { "1", "2" }, 60, 5)
                },
                DateTime.Now);

            var update = BusNetworkBuilder.Apply(g, data, new Dictionary<string, StationPoint>());

            Assert.DoesNotContain(g.GetNeighbors("Kadıköy"), c => c.Line == "4");
            Assert.Contains("Eski Durak", update.Orphans);
            Assert.Contains(g.GetNeighbors("Kadıköy"), c => c.Line == "11ÇB" && c.To == "Altıyol" && c.DurationSec == 141);
            Assert.Contains(g.GetNeighbors("Altıyol"), c => c.Line == "11ÇB" && c.To == "Moda" && c.DurationSec == 99);   // süre mesafeyle orantılı
            Assert.Contains(g.GetNeighbors("Kadıköy"), c => c.Vehicle == "Metrobüs");
            Assert.Equal(120, update.AverageSegmentSeconds);   // sadece otobüs: 240 sn / 2 ara
            Assert.Equal(900, g.GetNeighbors("Kadıköy").Single(c => c.Vehicle == "Dolmuş").DurationSec);   // otobüs dışı araca dokunulmaz
            Assert.Equal(40.99, update.Locations["Kadıköy"].Lat, 4);
            Assert.True(g.RemoveStop("Eski Durak"));
            Assert.False(g.RemoveStop("Kadıköy"));   // bağlantısı olan durak silinmez
        }

        // İETT'nin "M5" otobüsü (M5 metrosuna alternatif) metroyla aynı hat sayılmaz: ayrı adla eklenir
        [Fact]
        public void Apply_BusWithRailLineCode_GetsOwnName()
        {
            var g = new Graph();
            foreach (var s in new[] { "Üsküdar", "Fıstıkağacı" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Üsküdar", To = "Fıstıkağacı", Vehicle = "Metro", Line = "M5", DurationSec = 120 });
            var data = new GtfsData(
                new Dictionary<string, GtfsStop> { ["1"] = new("1", "1", "Üsküdar", 41.026, 29.015), ["2"] = new("2", "2", "Fıstıkağacı", 41.025, 29.032) },
                new List<GtfsRoute> { new("r1", "M5", "Otobüs", new() { "1", "2" }, 300, 10) },
                DateTime.Now);

            BusNetworkBuilder.Apply(g, data, new Dictionary<string, StationPoint>());

            var lines = g.GetNeighbors("Üsküdar").Select(c => (c.Vehicle, c.Line)).ToList();
            Assert.Contains(("Metro", "M5"), lines);
            Assert.Contains(("Otobüs", "M5" + BusNetworkBuilder.SameNameSuffix), lines);
            Assert.DoesNotContain(("Otobüs", "M5"), lines);
        }
    }
}
