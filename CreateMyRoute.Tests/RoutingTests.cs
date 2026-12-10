// ============================================================
// RoutingTests.cs — rota algoritmalarının testleri
// İçindekiler:
//   - Bfs.FindFewestStops: en az duraklı rota
//   - Bfs.FindFewestTransfers (0-1 BFS): en az aktarmalı rota; yürüme aktarma sayılmaz
//   - Dijkstra.FindFastest: en hızlı rota, aktarma cezası, allow / cost ayarları
//   - Dijkstra.AllTimesFrom: bütün duraklara süre, FindFastest ile tutarlı
//   - BestOrder: bütün sıraları tek tek deneyen yöntemle aynı sonucu verir
//   - Gerçek veri: 300 rastgele yolculukta algoritmalar birbiriyle tutarlı
//   - RoutePlanner: kartlar geçerli, birbirinden farklı, alternatifler etiketli
// ============================================================
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class BfsTests
    {
        [Fact]
        public void FindFewestStops_EnAzDurakluRotayıBulur()
        {
            var g = TestData.SmallGraph();

            var route = Bfs.FindFewestStops(g, "A", "D")!;

            Assert.Equal(2, route.StopCount);   // otobüs A→E→D (metro 3 durak)
            TestData.AssertValidRoute(route, "A", "D", g);
        }

        [Fact]
        public void FindFewestTransfers_AktarmasızRotayıSeçer()
        {
            var g = TestData.TransferGraph();

            var route = Bfs.FindFewestTransfers(g, "S", "T")!;

            Assert.Equal(0, route.TransferCount);
            Assert.All(route.Steps, s => Assert.Equal("L3", s.Line));
            TestData.AssertValidRoute(route, "S", "T", g);
        }

        [Fact]
        public void FindFewestTransfers_YürümeAktarmaSayılmaz()
        {
            // S ─L1─ X ~yürü~ Z ─L1─ T : aynı hatta yürüyerek devam etmek aktarma değil
            // S ─L2─ Y ─L3─ T          : 1 aktarma
            var g = new Graph();
            foreach (var s in new[] { "S", "X", "Z", "Y", "T" })
                g.AddStop(s);
            TestData.Add(g, "S", "X", "Metro", "L1", 1);
            TestData.Add(g, "X", "Z", "Yürüme", "", 1);
            TestData.Add(g, "Z", "T", "Metro", "L1", 1);
            TestData.Add(g, "S", "Y", "Metro", "L2", 1);
            TestData.Add(g, "Y", "T", "Metro", "L3", 1);

            var route = Bfs.FindFewestTransfers(g, "S", "T")!;

            Assert.Equal(0, route.TransferCount);
            Assert.Contains(route.Steps, s => s.Vehicle == "Yürüme");
        }

        [Fact]
        public void BağlantıYoksa_VeyaDurakBilinmiyorsa_NullDöner()
        {
            var g = TestData.SmallGraph();
            g.AddStop("Ada");   // hiçbir yere bağlı değil

            Assert.Null(Bfs.FindFewestStops(g, "A", "Ada"));
            Assert.Null(Bfs.FindFewestTransfers(g, "A", "Ada"));
            Assert.Null(Bfs.FindFewestStops(g, "A", "Yok"));
        }
    }

    public class DijkstraTests
    {
        [Fact]
        public void FindFastest_EnHızlıRotayıBulur()
        {
            var g = TestData.SmallGraph();

            var route = Dijkstra.FindFastest(g, "A", "D")!;

            Assert.Equal(6, route.TotalMinutes);   // metro 6 dk, otobüs 10 dk
            Assert.All(route.Steps, s => Assert.Equal("M1", s.Line));
            TestData.AssertValidRoute(route, "A", "D", g);
        }

        [Fact]
        public void FindFastest_AktarmaCezasıyla_SeçimDeğişir()
        {
            var g = TestData.TransferGraph();

            var fast = Dijkstra.FindFastest(g, "S", "T")!;                            // 2 dk < 8 (aktarmaya süre eklenmez)
            var fewTransfers = Dijkstra.FindFastest(g, "S", "T", transferPenaltyMin: 60)!;   // 2 + 60 ceza > 8

            Assert.Equal(1, fast.TransferCount);
            Assert.Equal(2, fast.EstimatedMinutes);   // ceza sadece seçim için, süreye eklenmez
            Assert.Equal(0, fewTransfers.TransferCount);
        }

        [Fact]
        public void FindFastest_Allow_İzinVerilmeyenBağlantıyıKullanmaz()
        {
            var g = TestData.SmallGraph();

            var route = Dijkstra.FindFastest(g, "A", "D", allow: c => c.Vehicle != "Metro")!;

            Assert.All(route.Steps, s => Assert.Equal("Otobüs", s.Vehicle));
        }

        [Fact]
        public void FindFastest_Cost_SeçimiDeğiştirir_GerçekSüreAynıKalır()
        {
            var g = TestData.SmallGraph();

            // Metroyu 10 kat pahalı göster: otobüs seçilir ama rotanın süresi gerçek süredir (10 dk)
            var route = Dijkstra.FindFastest(g, "A", "D", cost: c => c.Line == "M1" ? c.DurationSec * 10 : c.DurationSec)!;

            Assert.All(route.Steps, s => Assert.Equal("X", s.Line));
            Assert.Equal(10, route.TotalMinutes);
        }

        [Fact]
        public void AynıDurak_BoşRotaDöner()
        {
            Assert.Empty(Dijkstra.FindFastest(TestData.SmallGraph(), "A", "A")!.Steps);
        }

        [Fact]
        public void AllTimesFrom_FindFastestİleAynıSüreleriVerir()
        {
            var g = TestData.RealGraph;
            var times = Dijkstra.AllTimesFrom(g, "Taksim");

            foreach (var to in new[] { "Kadıköy", "Levent", "Yenikapı", "Üsküdar", "Bakırköy" })
                Assert.Equal(Dijkstra.FindFastest(g, "Taksim", to)!.EstimatedMinutes, times[to]);
        }
    }

    public class BestOrderTests
    {
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        public void Find_BütünSıralarıDeneyenYöntemleAynıSüreyiVerir(int placeCount)
        {
            var random = new Random(placeCount);
            int size = placeCount + 2;   // başlangıç + yerler + varış
            for (int round = 0; round < 50; round++)
            {
                var times = new int[size, size];
                for (int i = 0; i < size; i++)
                    for (int j = 0; j < size; j++)
                        times[i, j] = i == j ? 0 : random.Next(1, 100);

                int[] order = BestOrder.Find(times, placeCount);

                Assert.Equal(BruteForceBest(times, placeCount), Cost(times, order, placeCount));
                Assert.Equal(Enumerable.Range(1, placeCount), order.OrderBy(x => x));   // her yer bir kez
            }
        }

        private static int Cost(int[,] times, int[] order, int placeCount)
        {
            int total = 0, last = 0;
            foreach (int p in order)
            {
                total += times[last, p];
                last = p;
            }
            return total + times[last, placeCount + 1];
        }

        // Kıyas için en basit yöntem: bütün sıralamaları üret, en ucuzunu al
        private static int BruteForceBest(int[,] times, int placeCount)
        {
            int best = int.MaxValue;
            foreach (var order in Permutations(Enumerable.Range(1, placeCount).ToList()))
                best = Math.Min(best, Cost(times, order.ToArray(), placeCount));
            return best;
        }

        private static IEnumerable<List<int>> Permutations(List<int> items)
        {
            if (items.Count <= 1)
            {
                yield return new List<int>(items);
                yield break;
            }
            foreach (int first in items)
                foreach (var rest in Permutations(items.Where(x => x != first).ToList()))
                {
                    rest.Insert(0, first);
                    yield return rest;
                }
        }
    }

    // Gerçek İstanbul verisiyle: algoritmalar birbirini doğruluyor mu?
    public class RealDataRoutingTests
    {
        private static IEnumerable<(string From, string To)> RandomTrips(int count)
        {
            var stops = TestData.RealGraph.Stops.OrderBy(s => s, StringComparer.Ordinal).ToList();
            var random = new Random(2026);
            for (int i = 0; i < count; i++)
                yield return (stops[random.Next(stops.Count)], stops[random.Next(stops.Count)]);
        }

        [Fact]
        public void RastgeleYolculuklar_AlgoritmalarTutarlı()
        {
            var g = TestData.RealGraph;
            foreach (var (from, to) in RandomTrips(300))
            {
                if (from == to)
                    continue;
                var fastest = Dijkstra.FindFastest(g, from, to);
                var fewestStops = Bfs.FindFewestStops(g, from, to);
                var fewestTransfers = Bfs.FindFewestTransfers(g, from, to);
                if (fastest == null)
                {
                    Assert.Null(fewestStops);   // biri yol bulamıyorsa hiçbiri bulamamalı
                    continue;
                }

                TestData.AssertValidRoute(fastest, from, to, g);
                TestData.AssertValidRoute(fewestStops!, from, to, g);
                TestData.AssertValidRoute(fewestTransfers!, from, to, g);

                // Dijkstra'nın amacı tahmini süre: diğerleri ondan hızlı olamaz
                Assert.True(fastest.EstimatedMinutes <= fewestStops!.EstimatedMinutes, $"{from} → {to}");
                Assert.True(fastest.EstimatedMinutes <= fewestTransfers!.EstimatedMinutes, $"{from} → {to}");
                // BFS'in amacı durak sayısı, 0-1 BFS'inki aktarma sayısı
                Assert.True(fewestStops.StopCount <= fastest.StopCount, $"{from} → {to}");
                Assert.True(fewestTransfers.TransferCount <= fastest.TransferCount, $"{from} → {to}");

                // 0-1 BFS, aktarma cezası çok büyük Dijkstra ile aynı aktarma sayısını bulmalı
                var dijkstraTransfers = Dijkstra.FindFastest(g, from, to, transferPenaltyMin: 100_000)!;
                Assert.Equal(dijkstraTransfers.TransferCount, fewestTransfers.TransferCount);
            }
        }

        [Fact]
        public void RoutePlanner_KartlarGeçerli_BirbirindenFarklı_AlternatiflerEtiketli()
        {
            var g = TestData.RealGraph;
            var routes = new RoutePlanner(g).Plan("Taksim", "Kadıköy", RouteCriterion.Fastest);

            Assert.NotEmpty(routes);
            Assert.Contains("En kısa süre", routes[0].Label);   // seçilen ölçüt en üstte
            Assert.Equal(routes.Count, routes.Select(r => r.Signature).Distinct().Count());
            foreach (var r in routes)
                TestData.AssertValidRoute(r, "Taksim", "Kadıköy", g);

            // Alternatifler en hızlıdan çok yavaş olmamalı (en fazla %50, en az 15 dk fazla)
            int fastest = routes.Min(r => r.EstimatedMinutes);
            foreach (var alt in routes.Where(r => r.Label.StartsWith("Alternatif")))
                Assert.True(alt.EstimatedMinutes <= fastest + Math.Max(15, fastest / 2));
        }

        [Fact]
        public void RoutePlanner_SeçilenÖlçütEnÜstte()
        {
            var routes = new RoutePlanner(TestData.RealGraph).Plan("Taksim", "Kadıköy", RouteCriterion.MostRail);

            Assert.Contains("en çok raylı", routes[0].Label);
        }
    }
}
