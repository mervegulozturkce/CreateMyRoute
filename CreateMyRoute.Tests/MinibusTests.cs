// ============================================================
// MinibusTests.cs — İBB minibüs / taksi dolmuş verisi ve grafa uygulanması
// İçindekiler:
//   - Parse: GeoJSON'dan hat ve durak; büyük harfli ad, dolmuş durağında hat kodu, kapasite notu ve depolama alanı
//   - OnRoute: güzergâh çizgisinin üstündeki duraklar sırayla, uzaktakiler alınmaz
//   - PartJoins: uç uca değen çizgi parçalarının sınır durakları bağlanır (durağı olmayan parçanın üstünden de)
//   - SplitRoutes: aynı kodlu, birbirine değmeyen güzergâhlar kendi güzergâh adını alır
//   - Plan / Apply: ardışık duraklar iki yönde, eski minibüs silinir, ORS süresi olmayan parça eklenmez;
//     aynı yerde iki adla kayıtlı durak (≤ 2 sn) bağlanır, graf konumları uzaksa süreyi hız sınırı verir
//   - Trafik: minibüse trafiksiz süre katsayısı, otobüse tarife katsayısı
//   - SpeedLimits: minibüs / dolmuş / otobüs en fazla 15, yürüme 4 km/sa; metrobüs 100'ü aşarsa ortalama hız; rotada tahmini
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class MinibusTests
    {
        private const string Lines = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","properties":{"HAT_ADI":"X","GUZERGAH":"X","HATNO":"A37"},
               "geometry":{"type":"LineString","coordinates":[[29.000,41.000],[29.010,41.000]]}}]}
            """;

        private const string Stops = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","properties":{"DURAK_ADI":"BATI"},"geometry":{"type":"Point","coordinates":[29.001,41.0001]}},
              {"type":"Feature","properties":{"DURAK_ADI":"Doğu"},"geometry":{"type":"Point","coordinates":[29.009,40.9999]}},
              {"type":"Feature","properties":{"DURAK_ADI":"Orta"},"geometry":{"type":"Point","coordinates":[29.005,41.0000]}},
              {"type":"Feature","properties":{"DURAK_ADI":"Uzak"},"geometry":{"type":"Point","coordinates":[29.005,41.002]}}]}
            """;

        private const string DolmusLines = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","properties":{"HAT_ADI":"KADIKÖY - BOSTANCI","GUZERGAH":"Mevcut Güzergâh","HAT_NO":"D34"},
               "geometry":{"type":"MultiLineString","coordinates":[[[29.02,40.99],[29.09,40.96]]]}}]}
            """;

        private const string DolmusStops = """
            {"type":"FeatureCollection","features":[
              {"type":"Feature","properties":{"DURAK_ADI":"Rıhtım Cad. (4 araç)","ACIKLAMA":"KADIKÖY GRUBU/D34 KADIKÖY-BOSTANCI"},"geometry":{"type":"Point","coordinates":[29.021,40.9905]}},
              {"type":"Feature","properties":{"DURAK_ADI":"Depolama","ACIKLAMA":"KADIKÖY GRUBU/D34 KADIKÖY-BOSTANCI"},"geometry":{"type":"Point","coordinates":[29.03,40.98]}},
              {"type":"Feature","properties":{"DURAK_ADI":"Bağdat Cad. Bostancı ( 3 araç)","ACIKLAMA":"KADIKÖY GRUBU/D34 KADIKÖY-BOSTANCI"},"geometry":{"type":"Point","coordinates":[29.089,40.9605]}}]}
            """;

        private static MinibusData Data() => MinibusService.Parse(Lines, Stops, DolmusLines, DolmusStops, DateTime.Now);

        [Fact]
        public void Parse_ReadsLinesAndCleansDolmusStops()
        {
            var data = Data();

            Assert.Equal(new[] { ("A37", "Minibüs"), ("D34", "Dolmuş") }, data.Lines.Select(l => (l.Code, l.Vehicle)));
            Assert.Contains(data.Stops, s => s.Name == "Rıhtım Cad." && s.Line == "D34");
            Assert.Contains(data.Stops, s => s.Name == "Bağdat Cad. Bostancı");
            Assert.DoesNotContain(data.Stops, s => s.Name.Contains("Depolama"));
            Assert.Contains(data.Stops, s => s.Name == "Batı");   // büyük harfle yazılmış ad düzeltilir
        }

        [Fact]
        public void OnRoute_OrdersStopsAlongLineAndSkipsFarStops()
        {
            var data = Data();
            var stops = data.Stops.Where(s => s.Line == null)
                .Select((s, i) => new GtfsStop($"{i}", $"{i}", s.Name, s.At.Lat, s.At.Lon)).ToList();

            var on = MinibusNetworkBuilder.OnRoute(data.Lines[0].Parts[0], MinibusNetworkBuilder.Grid(stops));

            Assert.Equal(new[] { "Batı", "Orta", "Doğu" }, on.OrderBy(x => x.Along).Select(x => x.Stop.Name));   // "Uzak" ~220 m
        }

        [Fact]
        public void PartJoins_TouchingPartsLinkTheirBoundaryStops_ThroughStoplessPart()
        {
            // ARN7 gibi: J kavşağında uçtaki dönüş halkası ve ana yol; J'den K'ye durağı olmayan kısa parça, K'den devam
            GeoPoint J = new(41.0, 29.0), K = new(41.0, 29.002), far = new(41.0, 29.02);
            GtfsStop S(string n) => new(n, n, n, 41.0, 29.0);
            var loop = (new List<GeoPoint> { J, new(41.001, 29.0), J }, new List<GtfsStop> { S("Halka 1"), S("Halka 2") });
            var main = (new List<GeoPoint> { new(41.0, 28.98), J }, new List<GtfsStop> { S("Yol 1"), S("Yol 2") });
            var bridge = (new List<GeoPoint> { J, K }, new List<GtfsStop>());
            var rest = (new List<GeoPoint> { K, far }, new List<GtfsStop> { S("Devam 1"), S("Devam 2") });
            var other = (new List<GeoPoint> { new(41.1, 29.1), new(41.1, 29.2) }, new List<GtfsStop> { S("Uzak 1") });

            var joins = MinibusNetworkBuilder.PartJoins(new() { loop, main, bridge, rest, other })
                .Select(j => string.Join("|", new[] { j.A.Name, j.B.Name }.Order())).ToHashSet();

            Assert.Contains("Halka 1|Yol 2", joins);     // halkanın başı ana yolun son durağına
            Assert.Contains("Halka 2|Yol 2", joins);     // halkanın sonu da
            Assert.Contains("Devam 1|Yol 2", joins);     // durağı olmayan parçanın üstünden
            Assert.DoesNotContain(joins, j => j.Contains("Yol 1") || j.Contains("Devam 2") || j.Contains("Uzak"));
        }

        [Fact]
        public void SplitRoutes_SameCodeRoutesThatNeverMeet_GetTheirRouteNames()
        {
            StationPoint P = new("", "", 41.0, 29.0);
            MinibusSegment Seg(string line, string a, string b) => new(line, "Minibüs", a, b, P, P);
            var segments = new List<MinibusSegment>
            {
                Seg("A71", "Bakırköy", "Ataköy"), Seg("A71", "Ataköy", "Yenibosna"),   // 1. güzergâh
                Seg("A71", "Ataköy 4", "Şirinevler"), Seg("A71", "Şirinevler", "AVM"),  // 2. ve 3. güzergâh, 1.'yle durak paylaşmıyor
                Seg("A72", "X", "Y"), Seg("A72", "Y", "Z"),                             // tek parça: dokunulmaz
            };
            var routes = new List<string> { "Bakırköy-Yenibosna", "Bakırköy-Yenibosna", "Ataköy - Şirinevler", "Şirinevler-AVM", "R1", "R2" };

            var lines = MinibusNetworkBuilder.SplitRoutes(segments, routes).Select(s => s.Line).ToList();

            Assert.Equal(new[] { "A71 (Bakırköy-Yenibosna)", "A71 (Bakırköy-Yenibosna)", "A71 (Ataköy, Şirinevler, AVM)", "A71 (Ataköy, Şirinevler, AVM)", "A72", "A72" }, lines);
            Assert.Equal("A71", IettGtfsService.Code(lines[2]));   // dolmuş ücreti hat koduyla bulunur
        }

        [Fact]
        public void PlanAndApply_LinksConsecutiveStopsBothWaysWithOrsTimes()
        {
            var g = new Graph();
            g.AddStop("Eski A");
            g.AddStop("Eski B");
            g.AddConnection(new Connection { From = "Eski A", To = "Eski B", Vehicle = "Minibüs", Line = "Eski", DurationSec = 73 });

            var plan = MinibusNetworkBuilder.Plan(g, Data(), new Dictionary<string, StationPoint>());
            Assert.Equal(6, plan.Segments.Count);   // A37: Batı–Orta, Orta–Doğu; D34: Rıhtım–Bostancı (iki yön)

            var times = plan.Segments.Where(s => !(s.FromName == "Orta" && s.ToName == "Doğu"))   // bu parçanın süresi yok
                .ToDictionary(s => (s.From, s.To), s => new OrsTime(100, s.From.MetersTo(s.To) * 1.3, DateTime.Now));   // yol kuş uçuşundan biraz uzun
            var update = MinibusNetworkBuilder.Apply(g, plan, times);

            Assert.Empty(g.GetNeighbors("Eski A"));
            Assert.Equal(100, g.GetNeighbors("Batı").Single(c => c.Line == "A37").DurationSec);
            Assert.Contains(g.GetNeighbors("Doğu"), c => c.To == "Orta" && c.Line == "A37");
            Assert.DoesNotContain(g.GetNeighbors("Orta"), c => c.To == "Doğu");
            Assert.Contains(g.GetNeighbors("Rıhtım Cad."), c => c.To == "Bağdat Cad. Bostancı" && c.Vehicle == "Dolmuş");
            Assert.Equal((2, 5, 1), (update.Lines, update.Links, update.Missing));
        }

        [Fact]
        public void Apply_SamePlaceTwoNames_LinkedAndSpeedLimitedWhenGraphStopsAreFar()
        {
            // "Orta Yanı" Orta'dan ~17 m doğuda (İBB aynı yeri iki adla kaydetmiş gibi); ORS aralarına 1 sn diyor
            var stops = Stops.Replace("""{"DURAK_ADI":"Uzak"}""",
                """{"DURAK_ADI":"Orta Yanı"},"geometry":{"type":"Point","coordinates":[29.0052,41.0000]}},{"type":"Feature","properties":{"DURAK_ADI":"Uzak"}""");
            var data = MinibusService.Parse(Lines, stops, DolmusLines, DolmusStops, DateTime.Now);
            var plan = MinibusNetworkBuilder.Plan(new Graph(), data, new Dictionary<string, StationPoint>());
            var times = plan.Segments.ToDictionary(s => (s.From, s.To),
                s => new OrsTime(s.From.MetersTo(s.To) <= 40 ? 1 : 100, s.From.MetersTo(s.To) * 1.3, DateTime.Now));

            var g = new Graph();
            var update = MinibusNetworkBuilder.Apply(g, plan, times);
            Assert.Equal(1, g.GetNeighbors("Orta").Single(c => c.To == "Orta Yanı" && c.Line == "A37").DurationSec);
            Assert.Equal(0, update.Implausible);

            // Graftaki "Orta Yanı" (aynı adlı durakların ortası) 420 m uzakta görünse de bağlantı kalır; 1 sn'lik sahte hız
            // kalmasın diye SpeedLimits süreyi 420 m ÷ 15 km/sa yapar ve tahmini işaretler
            var at = new Dictionary<string, (double Lat, double Lon)> { ["Batı"] = (41.0001, 29.001), ["Orta"] = (41.0, 29.005), ["Orta Yanı"] = (41.0, 29.010) };   // Batı–Orta: 336 m / 100 sn, normal
            SpeedLimits.Apply(g, at);
            var link = g.GetNeighbors("Orta").Single(c => c.To == "Orta Yanı");
            Assert.True(link.Estimated);
            Assert.InRange(link.DurationSec, 95, 105);   // 420 m ÷ (15 km/sa = 4,17 m/sn) ≈ 101 sn
        }

        [Fact]
        public void SpeedLimits_TooFastLinksGetLimitOrAverageSpeed()
        {
            // Her ara 1 km. Minibüs A–B 6 dk (10 km/sa, dokunulmaz), B–C 2 sn → 15 km/sa ile 240 sn.
            // Metrobüs C–D 2 dk (30 km/sa), D–E 2 sn → metrobüs ortalaması (30 km/sa) ile 120 sn. Vapura dokunulmaz.
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C", "D", "E", "F" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Minibüs", Line = "M1", DurationSec = 360 });
            g.AddConnection(new Connection { From = "B", To = "C", Vehicle = "Minibüs", Line = "M1", DurationSec = 2 });
            g.AddConnection(new Connection { From = "C", To = "D", Vehicle = "Metrobüs", Line = "34", DurationSec = 120 });
            g.AddConnection(new Connection { From = "D", To = "E", Vehicle = "Metrobüs", Line = "34", DurationSec = 2 });
            g.AddConnection(new Connection { From = "E", To = "F", Vehicle = "Vapur", Line = "V", DurationSec = 2 });
            double step = 1000 / 111_195.0;   // 1 km enlem
            var at = new[] { "A", "B", "C", "D", "E", "F" }.Select((s, i) => (s, i))
                .ToDictionary(x => x.s, x => (41 + x.i * step, 29.0));

            var fixes = SpeedLimits.Apply(g, at).ToDictionary(f => f.Vehicle);

            Assert.Equal(2, fixes.Count);
            Assert.Equal(2, fixes["Minibüs"].Fixed);                    // iki yön
            Assert.Equal(15, fixes["Minibüs"].AverageKmh, 6);           // sınır hızı
            Assert.Equal(30, fixes["Metrobüs"].AverageKmh, 0);
            var bc = g.GetNeighbors("B").Single(c => c.To == "C");
            Assert.InRange(bc.DurationSec, 240, 241);                   // 1 km, 15 km/sa
            Assert.True(bc.Estimated);
            Assert.InRange(g.GetNeighbors("D").Single(c => c.To == "E").DurationSec, 120, 121);
            Assert.False(g.GetNeighbors("A").Single().Estimated);
            Assert.Equal(2, g.GetNeighbors("E").Single(c => c.To == "F").DurationSec);

            var route = new RouteResult { Steps = { g.GetNeighbors("A").Single(), bc } };
            Assert.True(route.GetLegs().Single().Estimated);
        }

        [Fact]
        public void SpeedLimits_WalkingNeverFasterThanFourKmh()
        {
            // 100 m: biri 2 dk (3 km/sa, dokunulmaz), öbürü 10 sn (36 km/sa) → 4 km/sa ile 90 sn
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C" })
                g.AddStop(s);
            g.AddDirected(new Connection { From = "A", To = "B", Vehicle = WalkingNetworkBuilder.Vehicle, DurationSec = 120 });
            g.AddDirected(new Connection { From = "B", To = "C", Vehicle = WalkingNetworkBuilder.Vehicle, DurationSec = 10 });
            double step = 100 / 111_195.0;
            var at = new Dictionary<string, (double Lat, double Lon)> { ["A"] = (41, 29), ["B"] = (41 + step, 29), ["C"] = (41 + 2 * step, 29) };

            var fix = Assert.Single(SpeedLimits.Apply(g, at));

            Assert.Equal(4, fix.AverageKmh, 6);
            Assert.Equal(120, g.GetNeighbors("A").Single().DurationSec);
            Assert.Equal(90, g.GetNeighbors("B").Single().DurationSec);
            Assert.True(g.GetNeighbors("B").Single().Estimated);
        }

        [Fact]
        public void WithTraffic_MinibusGetsFreeFlowFactorBusGetsScheduleFactor()
        {
            var g = new Graph();
            g.AddStop("A");
            g.AddStop("B");
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Otobüs", Line = "11", DurationSec = 100 });
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Minibüs", Line = "A37", DurationSec = 100 });
            var traffic = new TrafficStatus(54, DateTime.Now, DateTime.Now, 30.6);

            var busy = g.WithTraffic(v => v == "Minibüs" ? traffic.FreeFlowFactor : RouteResult.IsRoad(v) ? traffic.Factor : 1);

            Assert.Equal(154, busy.GetNeighbors("A").Single(c => c.Vehicle == "Minibüs").DurationSec);   // trafiksiz × 1,54
            Assert.Equal(118, busy.GetNeighbors("A").Single(c => c.Vehicle == "Otobüs").DurationSec);    // tarife × 1,18
        }
    }
}
