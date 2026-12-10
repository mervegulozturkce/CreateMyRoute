// ============================================================
// WalkingTests.cs — yürüme bağlantıları (OpenRouteService süreleri)
// İçindekiler:
//   - Candidates: kuş uçuşu yakın çiftler iki yönde, uzaklar ve aynı durak sorulmaz
//   - Batches: her sorgu ORS'nin 3500 süre sınırında, her çift bir sorguda
//   - ToAsk: önbellekte olmayanların hepsi, eskimişlerden en eskiler (yenileme günlere yayılır), tazeler sorulmaz
//   - Apply: eski yürüme silinir, ORS yol mesafesi 4 km/sa ile süre, 10 dk'yı geçmeyenler tek yönlü eklenir
//   - OrsTime.IsImplausible: ≤ 2 sn ya da kuş uçuşundan kısa yol (yanlış yere oturtulmuş nokta) kullanılmaz
//   - Graph.AddDirected / RemoveVehicle: bağlantı sayacı
//   - Arama: art arda iki yürüme yok (iki kısa yürüyüş 10 dk sınırını aşmasın), yürü-bin-yürü olur
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class WalkingTests
    {
        // Gerçek konumlar (İBB / İETT)
        private static readonly StationPoint Sirkeci = new("Sirkeci", "", 41.0153, 28.9770);
        private static readonly StationPoint Eminonu = new("Eminönü", "", 41.0171, 28.9744);
        private static readonly StationPoint Kadikoy = new("Kadıköy", "", 40.9905, 29.0237);

        [Fact]
        public void OrsTime_ImplausibleResults()
        {
            var a = new StationPoint("A", "", 41.0, 29.0);
            var b = new StationPoint("B", "", 41.0009, 29.0);   // 100 m kuzeyde
            var same = new StationPoint("A'", "", 41.00005, 29.0);   // 5,6 m

            Assert.False(new OrsTime(90, 120, DateTime.Now).IsImplausible(a, b));   // 120 m yol: olağan
            Assert.True(new OrsTime(2, 3, DateTime.Now).IsImplausible(a, b));       // 100 m'ye 2 sn
            Assert.True(new OrsTime(40, 60, DateTime.Now).IsImplausible(a, b));     // yol (60 m) kuş uçuşundan (100 m) kısa
            Assert.False(new OrsTime(95, 92, DateTime.Now).IsImplausible(a, b));    // 10 m pay içinde
            Assert.False(new OrsTime(1, 1, DateTime.Now).IsImplausible(a, same));   // aynı yer
        }

        [Fact]
        public void Candidates_NearPairsBothWays_FarPairsSkipped()
        {
            var locations = new Dictionary<string, StationPoint> { ["Sirkeci"] = Sirkeci, ["Eminönü"] = Eminonu, ["Kadıköy"] = Kadikoy };

            var pairs = WalkingNetworkBuilder.Candidates(locations);

            Assert.Equal(2, pairs.Count);   // Sirkeci ↔ Eminönü (~300 m); Kadıköy karşı kıyıda
            Assert.Contains((Sirkeci, Eminonu), pairs);
            Assert.Contains((Eminonu, Sirkeci), pairs);
        }

        [Fact]
        public void Candidates_FindsNeighbourAcrossGridCells()
        {
            // Hücre sınırının (boylam 28.98) iki yanında, ~700 m
            var a = new StationPoint("A", "", 41.0, 28.9759);
            var b = new StationPoint("B", "", 41.0, 28.9841);

            Assert.Equal(2, WalkingNetworkBuilder.Candidates(new Dictionary<string, StationPoint> { ["A"] = a, ["B"] = b }).Count);
        }

        [Fact]
        public void Batches_StayUnderLimitAndCoverEveryPair()
        {
            var points = Enumerable.Range(0, 30).Select(i => new StationPoint($"S{i}", "", 41 + i * 0.001, 29)).ToList();
            var pairs = points.SelectMany(a => points.Where(b => b != a).Select(b => (a, b))).ToList();   // 870 çift

            var batches = OrsMatrixService.Batches(pairs, max: 100);

            Assert.All(batches, b => Assert.True(b.Sources.Count * b.Targets.Count <= 100));
            var covered = batches.SelectMany(b => b.Sources.SelectMany(s => b.Targets.Select(t => (s, t)))).ToHashSet();
            Assert.All(pairs, p => Assert.Contains(p, covered));
        }

        [Fact]
        public void ToAsk_AbsentAllStaleOldestFirstFreshNever()
        {
            var now = new DateTime(2026, 12, 8);
            var points = Enumerable.Range(0, OrsMatrixService.RefreshPerRun + 20)
                .Select(i => new StationPoint($"S{i}", "", 41, 29 + i * 0.00001)).ToList();
            var pairs = points.Skip(1).Select(p => (points[0], p)).ToList();
            var cache = new Dictionary<string, OrsTime>();
            for (int i = 0; i < pairs.Count - 1; i++)   // sonuncusu önbellekte yok
            {
                var asked = i < 10 ? now : now - OrsMatrixService.MaxAge - TimeSpan.FromHours(i);   // ilk 10 taze, diğerleri eski
                cache[OrsMatrixService.Key(pairs[i].Item1, pairs[i].Item2)] = new OrsTime(60, 80, asked);
            }

            var ask = OrsMatrixService.ToAsk(pairs, cache, now);

            Assert.Equal(1 + OrsMatrixService.RefreshPerRun, ask.Count);
            Assert.Contains(pairs[^1], ask);                                   // hiç sorulmamış
            Assert.DoesNotContain(pairs[0], ask);                               // taze
            Assert.Contains(pairs[^2], ask);                                    // en eski
            Assert.DoesNotContain(pairs[10], ask);                              // eski ama sırası gelmedi (en yenisi)
        }

        [Fact]
        public void Batches_SplitsTargetsOfOneSourceOverLimit()
        {
            var source = new StationPoint("K", "", 41, 29);
            var pairs = Enumerable.Range(0, 250).Select(i => (source, new StationPoint($"H{i}", "", 41, 29 + i * 0.0001))).ToList();

            var batches = OrsMatrixService.Batches(pairs, max: 100);

            Assert.Equal(3, batches.Count);
            Assert.All(batches, b => Assert.True(b.Targets.Count <= 100));
        }

        [Fact]
        public void Apply_ReplacesOldWalksWithOrsTimesUpToTenMinutes()
        {
            var g = new Graph();
            foreach (var s in new[] { "Sirkeci", "Eminönü", "Kadıköy", "Haydarpaşa" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "Eminönü", To = "Sirkeci", Vehicle = "Yürüme", Line = "", DurationSec = 300 });     // elle yazılmış
            g.AddConnection(new Connection { From = "Kadıköy", To = "Haydarpaşa", Vehicle = "Yürüme", Line = "", DurationSec = 600 });
            var haydarpasa = new StationPoint("Haydarpaşa", "", 40.9966, 29.0181);
            var now = DateTime.Now;
            var walks = new Dictionary<(StationPoint, StationPoint), OrsTime>
            {
                [(Sirkeci, Eminonu)] = new(250.4, 330, now),
                [(Eminonu, Sirkeci)] = new(262, 345, now),          // ters yön farklı olabilir
                [(Kadikoy, haydarpasa)] = new(780, 1080, now),      // 13 dk: 10 dk sınırının üstünde
                [(haydarpasa, Kadikoy)] = new(null, null, now)      // yaya yolu yok
            };

            var update = WalkingNetworkBuilder.Apply(g, walks);

            // Süre ORS'un yol mesafesinden 4 km/sa ile: 330 m → 297 sn, 345 m → 310,5 → 311 sn (yukarı)
            Assert.Equal(297, g.GetNeighbors("Sirkeci").Single(c => c.Vehicle == "Yürüme").DurationSec);
            Assert.Equal(311, g.GetNeighbors("Eminönü").Single(c => c.Vehicle == "Yürüme").DurationSec);
            Assert.Empty(g.GetNeighbors("Kadıköy"));
            Assert.Equal(2, update.Links);
            Assert.Equal(new[] { "Haydarpaşa – Kadıköy" }, update.Removed);
            Assert.Equal(1, g.ConnectionCount);   // iki yönlü tek yürüme
        }

        [Fact]
        public void AddDirected_And_RemoveVehicle_KeepConnectionCount()
        {
            var g = new Graph();
            g.AddStop("A");
            g.AddStop("B");
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Metro", Line = "M1", DurationSec = 60 });

            g.AddDirected(new Connection { From = "A", To = "B", Vehicle = "Yürüme", Line = "", DurationSec = 200 });
            Assert.Equal(2, g.ConnectionCount);
            g.AddDirected(new Connection { From = "B", To = "A", Vehicle = "Yürüme", Line = "", DurationSec = 210 });
            Assert.Equal(2, g.ConnectionCount);
            Assert.DoesNotContain(g.GetNeighbors("B"), c => c.Vehicle == "Yürüme" && c.DurationSec != 210);

            g.RemoveVehicle("Yürüme");
            Assert.Equal(1, g.ConnectionCount);
            Assert.All(g.GetNeighbors("A"), c => Assert.Equal("M1", c.Line));
        }
    
        // A ─yürü 6─ B ─yürü 6─ C   (iki yürüyüş: 12 dk, yasak)
        // A ─X 8──── D ─X 8──── C   (otobüs: 16 dk)
        private static Graph WalkChain()
        {
            var g = new Graph();
            foreach (var s in new[] { "A", "B", "C", "D" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "A", To = "B", Vehicle = "Yürüme", Line = "", DurationSec = 360 });
            g.AddConnection(new Connection { From = "B", To = "C", Vehicle = "Yürüme", Line = "", DurationSec = 360 });
            g.AddConnection(new Connection { From = "A", To = "D", Vehicle = "Otobüs", Line = "X", DurationSec = 480 });
            g.AddConnection(new Connection { From = "D", To = "C", Vehicle = "Otobüs", Line = "X", DurationSec = 480 });
            return g;
        }

        [Fact]
        public void Search_NeverChainsTwoWalks()
        {
            var g = WalkChain();

            foreach (var route in new[] { Dijkstra.FindFastest(g, "A", "C"), Bfs.FindFewestStops(g, "A", "C"), Bfs.FindFewestTransfers(g, "A", "C") })
                Assert.Equal(new[] { "X", "X" }, route!.Steps.Select(s => s.Line));
            Assert.Equal(16, Dijkstra.AllTimesFrom(g, "A")["C"]);
        }

        [Fact]
        public void Search_AllowsWalkRideWalk()
        {
            var g = WalkChain();
            g.AddStop("E");
            g.AddConnection(new Connection { From = "C", To = "E", Vehicle = "Yürüme", Line = "", DurationSec = 120 });

            var route = Dijkstra.FindFastest(g, "B", "E")!;   // B → A yürü, X ile C, C → E yürü

            Assert.Equal(new[] { "", "X", "X", "" }, route.Steps.Select(s => s.Line));
        }
}
}
