// ============================================================
// MinibusTests.cs — İBB minibüs / taksi dolmuş verisi ve grafa uygulanması
// İçindekiler:
//   - Parse: GeoJSON'dan hat ve durak; büyük harfli ad, dolmuş durağında hat kodu, kapasite notu ve depolama alanı
//   - OnRoute: güzergâh çizgisinin üstündeki duraklar sırayla, uzaktakiler alınmaz
//   - Plan / Apply: ardışık duraklar iki yönde, eski minibüs silinir, ORS süresi olmayan parça eklenmez;
//     aynı yerde iki adla kayıtlı durak (≤ 2 sn) yalnızca graftaki konumları da yakınsa bağlanır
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
        public void Apply_SamePlaceTwoNames_LinkedOnlyWhenGraphStopsAreClose()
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

            // Graftaki "Orta Yanı" 420 m uzakta: 1 sn'lik bağlantı sahte olurdu, eklenmez
            var far = new Dictionary<string, StationPoint> { ["Orta Yanı"] = new("Orta Yanı", "", 41.0, 29.010) };
            var g2 = new Graph();
            var update2 = MinibusNetworkBuilder.Apply(g2, plan, times, far);
            Assert.DoesNotContain(g2.GetNeighbors("Orta"), c => c.To == "Orta Yanı");
            Assert.Equal(2, update2.Implausible);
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
