// ============================================================
// StationWalkTests.cs — aktarma istasyonunda hatlar arası peron yürüyüşü
// İçindekiler:
//   - RailNetworkBuilder.TransferPairs: aynı durakta ayrı yerdeki iki hattın peronu, iki yön; aynı yerdekiler sorulmaz
//   - Dijkstra + Schedule: yürüyüş binişe eklenir, aktarma payını kapsar, aynı hatta devamda yürüme yok
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class StationWalkTests
    {
        private static int At(int hour, int minute) => hour * 3600 + minute * 60;

        [Fact]
        public void TransferPairs_OnlyDistantPlatformsOfSameStop()
        {
            var platforms = new Dictionary<(string Stop, string Line), StationPoint>
            {
                [("Yenikapı", "M1A")] = new("Yenikapı M1", "M1A", 41.0050, 28.9510),
                [("Yenikapı", "M2")] = new("Yenikapı M2", "M2", 41.0060, 28.9510),         // ~111 m kuzeyde
                [("Yenikapı", "MARMARAY")] = new("Yenikapı", "MARMARAY", 41.0050, 28.95105), // ~4 m: aynı yer sayılır
                [("Taksim", "M2")] = new("Taksim", "M2", 41.0369, 28.9850),                  // tek hat
            };

            var pairs = RailNetworkBuilder.TransferPairs(platforms);

            Assert.Equal(4, pairs.Count);   // M1A↔M2, MARMARAY↔M2 (iki yön)
            Assert.Contains(pairs, p => p.FromLine == "M1A" && p.ToLine == "M2");
            Assert.Contains(pairs, p => p.FromLine == "M2" && p.ToLine == "M1A");
            Assert.DoesNotContain(pairs, p => p.FromLine == "M1A" && p.ToLine == "MARMARAY");
            Assert.All(pairs, p => Assert.Equal("Yenikapı", p.From.Name));   // ORS sorgusunda durak adıyla
        }

        // S —M1 (6 dk)→ X —M2 (5 dk)→ T; M1 08:00'de kalkar, X'e 08:06'da varır, M2 X'ten 08:10 ve 08:20
        private static (Graph Graph, Timetable Table) Network()
        {
            var g = new Graph();
            foreach (var s in new[] { "S", "X", "T" })
                g.AddStop(s);
            TestData.Add(g, "S", "X", "Metro", "M1", 6);
            TestData.Add(g, "X", "T", "Metro", "M2", 5);
            var t = new Timetable();
            t.Add("M1", "S", "X", At(8, 0));
            t.Add("M2", "X", "T", At(8, 10));
            t.Add("M2", "X", "T", At(8, 20));
            return (g, t);
        }

        [Fact]
        public void LongWalk_MissesTrain_AndIsCounted()
        {
            var (g, t) = Network();
            var board = new DepartureBoard(new[] { t }, stationWalks: new Dictionary<(string, string, string), int> { [("X", "M1", "M2")] = 300 });

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 0))!;
            Assert.True(route.Schedule(board, At(8, 0)));

            // 08:06 X → 5 dk peron yürüyüşü → 08:11 (pay yürüyüşün içinde) → 08:20 tren (9 dk bekleme) → 08:25 T
            var transfer = route.Boardings[1];
            Assert.Equal(300, transfer.WalkSec);
            Assert.Equal(At(8, 20), transfer.At);
            Assert.Equal(9 * 60, transfer.WaitSec);
            Assert.Equal(300, route.StationWalkSeconds);
            Assert.Equal(25, route.EstimatedMinutes);
            Assert.Equal(0, route.Boardings[0].WalkSec);   // ilk biniş: aktarma değil
        }

        [Fact]
        public void ShortWalk_FitsInsideTransferMargin()
        {
            var (g, t) = Network();
            var board = new DepartureBoard(new[] { t }, stationWalks: new Dictionary<(string, string, string), int> { [("X", "M1", "M2")] = 120 });

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 0))!;
            route.Schedule(board, At(8, 0));

            // 08:06 + 2 dk yürüme + 1 dk kalan pay = 08:09 → 08:10 trene yetişir (yürüme dahil 4 dk aktarma, eskisiyle aynı)
            Assert.Equal(At(8, 10), route.Boardings[1].At);
            Assert.Equal(120, route.Boardings[1].WalkSec);
            Assert.Equal(2 * 60, route.Boardings[1].WaitSec);
            Assert.Equal(15, route.EstimatedMinutes);
        }

        [Fact]
        public void NoWalk_WhenPairUnknown()
        {
            var (g, t) = Network();
            var board = new DepartureBoard(new[] { t });

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 0))!;
            route.Schedule(board, At(8, 0));

            Assert.Equal(0, route.Boardings[1].WalkSec);
            Assert.Equal(At(8, 10), route.Boardings[1].At);
            Assert.Equal(15, route.EstimatedMinutes);
        }
    }
}
