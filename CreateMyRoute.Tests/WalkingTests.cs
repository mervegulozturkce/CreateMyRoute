// ============================================================
// WalkingTests.cs — yürüme bağlantıları (OpenRouteService süreleri)
// İçindekiler:
//   - Candidates: kuş uçuşu yakın çiftler iki yönde, uzaklar ve aynı durak sorulmaz
//   - Batches: her sorgu ORS'nin 3500 süre sınırında, her çift bir sorguda
//   - Apply: eski yürüme silinir, 10 dk'yı geçmeyen ORS süreleri tek yönlü eklenir
//   - Graph.AddDirected / RemoveVehicle: bağlantı sayacı
// ============================================================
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

            var batches = WalkingService.Batches(pairs, max: 100);

            Assert.All(batches, b => Assert.True(b.Sources.Count * b.Targets.Count <= 100));
            var covered = batches.SelectMany(b => b.Sources.SelectMany(s => b.Targets.Select(t => (s, t)))).ToHashSet();
            Assert.All(pairs, p => Assert.Contains(p, covered));
        }

        [Fact]
        public void Batches_SplitsTargetsOfOneSourceOverLimit()
        {
            var source = new StationPoint("K", "", 41, 29);
            var pairs = Enumerable.Range(0, 250).Select(i => (source, new StationPoint($"H{i}", "", 41, 29 + i * 0.0001))).ToList();

            var batches = WalkingService.Batches(pairs, max: 100);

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
            var walks = new Dictionary<(StationPoint, StationPoint), WalkTime>
            {
                [(Sirkeci, Eminonu)] = new(250.4, 330, now),
                [(Eminonu, Sirkeci)] = new(262, 345, now),          // ters yön farklı olabilir
                [(Kadikoy, haydarpasa)] = new(780, 1080, now),      // 13 dk: 10 dk sınırının üstünde
                [(haydarpasa, Kadikoy)] = new(null, null, now)      // yaya yolu yok
            };

            var update = WalkingNetworkBuilder.Apply(g, walks);

            Assert.Equal(250, g.GetNeighbors("Sirkeci").Single(c => c.Vehicle == "Yürüme").DurationSec);
            Assert.Equal(262, g.GetNeighbors("Eminönü").Single(c => c.Vehicle == "Yürüme").DurationSec);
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
    }
}
