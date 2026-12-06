// ============================================================
// GraphTests.cs — graf, kapalı yollar ve trafik testleri
// İçindekiler:
//   - Kurma: bağlantı iki yönlü eklenir, bilinmeyen durak hata verir
//   - RemoveLine: hat silinince rota başka yoldan gider
//   - CloseStop: kapalı durakta araç durmadan geçer, yürüme bağlantısı kalır
//   - WithClosures / Clone: kapanış kopyaya uygulanır, asıl graf bozulmaz
//   - WithTraffic: otobüs süresi uzar / kısalır, metro ve asıl graf değişmez
//   - Gerçek veri: M2 kapalıyken Taksim → Kadıköy rotasında M2 yok
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Tests
{
    public class GraphTests
    {
        [Fact]
        public void AddConnection_İkiYönlüEkler()
        {
            var g = TestData.SmallGraph();

            Assert.Contains(g.GetNeighbors("A"), c => c.To == "B" && c.Line == "M1");
            Assert.Contains(g.GetNeighbors("B"), c => c.To == "A" && c.Line == "M1");
            Assert.Equal(5, g.StopCount);
            Assert.Equal(5, g.ConnectionCount);
        }

        [Fact]
        public void AddConnection_BilinmeyenDurak_HataVerir()
        {
            var g = TestData.SmallGraph();

            Assert.Throws<ArgumentException>(() => TestData.Add(g, "A", "Z", "Metro", "M1", 1));
        }

        [Fact]
        public void RemoveLine_HatSilinince_RotaBaşkaYoldanGider()
        {
            var g = TestData.SmallGraph();
            g.RemoveLine("M1");

            var route = Dijkstra.FindFastest(g, "A", "D")!;

            Assert.All(route.Steps, s => Assert.Equal("X", s.Line));   // sadece otobüs kaldı
            Assert.Equal(2, g.ConnectionCount);
        }

        [Fact]
        public void CloseStop_AraçDurmadanGeçer_SüreDeğişmez()
        {
            var g = TestData.SmallGraph();
            g.CloseStop("B");

            var route = Dijkstra.FindFastest(g, "A", "D")!;

            Assert.DoesNotContain(route.Steps, s => s.From == "B" || s.To == "B");   // B'de inilip binilmiyor
            Assert.Equal(6, route.TotalMinutes);                                       // A→C (2+2) + C→D (2)
            Assert.All(route.Steps, s => Assert.Equal("M1", s.Line));
            TestData.AssertValidRoute(route, "A", "D", g);
        }

        [Fact]
        public void CloseStop_YürümeBağlantısıKalır()
        {
            var g = TestData.SmallGraph();
            g.AddStop("W");
            TestData.Add(g, "B", "W", "Yürüme", "", 3);

            g.CloseStop("B");

            Assert.Contains(g.GetNeighbors("B"), c => c.To == "W" && c.Vehicle == "Yürüme");
            Assert.DoesNotContain(g.GetNeighbors("B"), c => c.Line == "M1");
        }

        [Fact]
        public void WithClosures_KopyayaUygular_AsılGrafBozulmaz()
        {
            var g = TestData.SmallGraph();

            // Metro kapalı, E durağı kapalı: otobüs E'de durmadan A'dan D'ye gider (5 + 5 dk)
            var closed = g.WithClosures(new[] { "M1" }, new[] { "E" });

            Assert.NotSame(g, closed);
            var route = Dijkstra.FindFastest(closed, "A", "D")!;
            Assert.Equal("A", route.Steps.Single().From);
            Assert.Equal("D", route.Steps.Single().To);
            Assert.Equal("X", route.Steps.Single().Line);
            Assert.Equal(10, route.TotalMinutes);

            Assert.Contains(g.GetNeighbors("A"), c => c.Line == "M1");   // asıl graf olduğu gibi
            Assert.Contains(g.GetNeighbors("E"), c => c.Line == "X");
            Assert.Equal(5, g.ConnectionCount);
        }

        [Fact]
        public void WithClosures_KapanışYoksa_AynıGrafıDöndürür()
        {
            var g = TestData.SmallGraph();

            Assert.Same(g, g.WithClosures(Array.Empty<string>(), Array.Empty<string>()));
        }

        [Fact]
        public void WithTraffic_OtobüsSüresiUzar_MetroVeAsılGrafDeğişmez()
        {
            var g = TestData.SmallGraph();

            var busy = g.WithTraffic(1.4);

            Assert.Equal(420, busy.GetNeighbors("A").Single(c => c.Line == "X").DurationSec);   // 5 dk × 1,4 = 7 dk
            Assert.Equal(120, busy.GetNeighbors("A").Single(c => c.Line == "M1").DurationSec);
            Assert.Equal(300, g.GetNeighbors("A").Single(c => c.Line == "X").DurationSec);
        }

        [Fact]
        public void WithTraffic_TrafikOrtalamadanAzsa_OtobüsSüresiKısalır()
        {
            var g = TestData.SmallGraph();

            Assert.Equal(240, g.WithTraffic(0.8).GetNeighbors("A").Single(c => c.Line == "X").DurationSec);   // 5 dk × 0,8 = 4 dk
        }

        [Fact]
        public void WithTraffic_TrafikOrtalamadaysa_AynıGrafıDöndürür()
        {
            var g = TestData.SmallGraph();

            Assert.Same(g, g.WithTraffic(1));
        }

        [Fact]
        public void WithTraffic_YoğunTrafikte_RotaOtobüstenRaylıyaGeçer()
        {
            // A ─otobüs(5)─ D  ile  A ─metro(7)─ D: trafik yokken otobüs, 1,5 katta (8 dk) metro
            var g = new Graph();
            g.AddStop("A");
            g.AddStop("D");
            TestData.Add(g, "A", "D", "Otobüs", "X", 5);
            TestData.Add(g, "A", "D", "Metro", "M1", 7);

            Assert.Equal("X", Dijkstra.FindFastest(g, "A", "D")!.Steps.Single().Line);
            Assert.Equal("M1", Dijkstra.FindFastest(g.WithTraffic(1.5), "A", "D")!.Steps.Single().Line);
        }

        [Fact]
        public void GerçekVeri_M2Kapalıyken_TaksimKadıköyRotasındaM2Yok()
        {
            var closed = TestData.RealGraph.WithClosures(new[] { "M2" }, Array.Empty<string>());

            var route = Dijkstra.FindFastest(closed, "Taksim", "Kadıköy")!;

            Assert.DoesNotContain(route.Steps, s => s.Line == "M2");
            TestData.AssertValidRoute(route, "Taksim", "Kadıköy", closed);
        }
    }
}
