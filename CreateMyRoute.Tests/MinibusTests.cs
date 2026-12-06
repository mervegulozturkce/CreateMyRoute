// ============================================================
// MinibusTests.cs — İBB minibüs / taksi dolmuş verisi ve grafa uygulanması
// İçindekiler:
//   - Parse: GeoJSON'dan hat ve durak; büyük harfli ad, dolmuş durağında hat kodu, kapasite notu ve depolama alanı
//   - OnRoute: güzergâh çizgisinin üstündeki duraklar sırayla, uzaktakiler alınmaz
//   - Plan / Apply: ardışık duraklar iki yönde, eski minibüs silinir, ORS süresi olmayan parça eklenmez
//   - Trafik: minibüse trafiksiz süre katsayısı, otobüse tarife katsayısı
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
                .ToDictionary(s => (s.From, s.To), s => new OrsTime(100, 700, DateTime.Now));
            var update = MinibusNetworkBuilder.Apply(g, plan, times);

            Assert.Empty(g.GetNeighbors("Eski A"));
            Assert.Equal(100, g.GetNeighbors("Batı").Single(c => c.Line == "A37").DurationSec);
            Assert.Contains(g.GetNeighbors("Doğu"), c => c.To == "Orta" && c.Line == "A37");
            Assert.DoesNotContain(g.GetNeighbors("Orta"), c => c.To == "Doğu");
            Assert.Contains(g.GetNeighbors("Rıhtım Cad."), c => c.To == "Bağdat Cad. Bostancı" && c.Vehicle == "Dolmuş");
            Assert.Equal((2, 5, 1), (update.Lines, update.Links, update.Missing));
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
