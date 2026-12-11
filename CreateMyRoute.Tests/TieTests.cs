// ============================================================
// TieTests.cs — eşit süreli rotalardan hangisi seçilir
// İçindekiler:
//   - Aynı otobüse aktarmasız binen yol, aktarmayla yetişen yola tercih edilir
//   - Aynı otobüse yakın durakta bekleyen yol, uzak durağa yürüyen yola tercih edilir
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class TieTests
    {
        private static int At(int hour, int minute) => hour * 3600 + minute * 60;

        [Fact]
        public void EqualTime_PrefersFewerTransfers()
        {
            // A: S 08:05 → M 08:10 → T 08:20. B: S 08:00 → M 08:04, M'de A'ya aktarma. İkisi de 08:20'de T'de.
            var g = new Graph();
            foreach (var s in new[] { "S", "M", "T" })
                g.AddStop(s);
            TestData.Add(g, "S", "M", "Otobüs", "A", 5);
            TestData.Add(g, "M", "T", "Otobüs", "A", 10);
            TestData.Add(g, "S", "M", "Otobüs", "B", 4);
            var t = new Timetable();
            t.Add("A", "S", "M", At(8, 5));
            t.Add("A", "M", "T", At(8, 10));
            t.Add("B", "S", "M", At(8, 0));
            var board = new DepartureBoard(new[] { t });

            var route = Dijkstra.FindFastest(g, "S", "T", departures: board, startClock: At(8, 0))!;
            route.Schedule(board, At(8, 0));

            Assert.Equal(20, route.EstimatedMinutes);
            Assert.Equal(0, route.TransferCount);
            Assert.All(route.Steps, s => Assert.Equal("A", s.Line));
        }

        [Fact]
        public void EqualTime_PrefersLessWalking()
        {
            // K: Q 08:08 → P 08:09 → T 08:19. O'dan P'ye 1 dk, Q'ya 8 dk yürüme; ikisi de aynı otobüse biner.
            var g = new Graph();
            foreach (var s in new[] { "O", "P", "Q", "T" })
                g.AddStop(s);
            g.AddConnection(new Connection { From = "O", To = "P", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 60 });
            g.AddConnection(new Connection { From = "O", To = "Q", Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = 480 });
            TestData.Add(g, "Q", "P", "Otobüs", "K", 1);
            TestData.Add(g, "P", "T", "Otobüs", "K", 10);
            var t = new Timetable();
            t.Add("K", "Q", "P", At(8, 8));
            t.Add("K", "P", "T", At(8, 9));
            var board = new DepartureBoard(new[] { t });

            var route = Dijkstra.FindFastest(g, "O", "T", departures: board, startClock: At(8, 0))!;
            route.Schedule(board, At(8, 0));

            Assert.Equal(19, route.EstimatedMinutes);
            Assert.Equal("P", route.Steps[0].To);   // yakın durağa yürüyüp bekler
        }
    }
}
