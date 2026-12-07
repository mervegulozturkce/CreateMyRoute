// ============================================================
// RoutePlanner.cs — bir yolculuk için rota seçeneklerini hazırlar
// İçindekiler:
//   - Plan: farklı stratejilerle (Dijkstra, BFS, sadece raylı, yürümesiz, vapurlu) aday rotalar, her ölçütte en iyisi (MergeSort)
//   - AddAlternatives: ceza yöntemiyle farklı hatlardan giden alternatif rotalar
//   - LinesOf: rotanın bindiği hatlar
// ============================================================
//RoutePlanner, kullanıcıya birkaç farklı rota seçeneği hazırlayan sınıf.
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Aynı yolculuk için farklı stratejilerle aday rotalar üretir; her ölçütte (en kısa süre,
    // en az aktarma...) en iyi olanı seçer. Seçilen ölçütün rotası en üstte.
    public class RoutePlanner(Graph graph)
    {
        // Alternatif rotalar: en fazla kaç tane gösterilsin, en fazla kaç kez denensin
        private const int MaxAlternatives = 2;
        private const int MaxAlternativeTries = 4;

        // Gösterilen rotaların hatları Dijkstra'ya bu kat pahalı gösterilir (sadece seçim için; ekrandaki süre gerçek süre)
        private const int PenaltyFactor = 2;

        // network: kapanışlar uygulanmış graf (null = asıl graf)
        public List<RouteResult> Plan(string from, string to, RouteCriterion criterion, Graph? network = null)
        {
            var g = network ?? graph;
            var candidates = new List<RouteResult>();
            var seen = new HashSet<string>();

            void Add(RouteResult? route)
            {
                if (route == null || route.Steps.Count == 0)
                    return;
                if (seen.Add(route.Signature))
                    candidates.Add(route);   // aynı rotayı başka bir strateji bulduysa tekrar ekleme
            }

            // Farklı stratejilerle aday rotalar. Birbirinden bağımsızlar (graf sadece okunur): aynı anda çalışırlar,
            // sonuçlar yine bu sırayla eklenir (aynı rotayı iki strateji bulursa öndeki kalır)
            var strategies = new Func<RouteResult?>[]
            {
                () => Dijkstra.FindFastest(g, from, to),                                  // en hızlı
                () => Dijkstra.FindFastest(g, from, to, transferPenaltyMin: 20),          // az aktarmalı
                () => Dijkstra.FindFastest(g, from, to, transferPenaltyMin: 60),          // en az aktarmalı
                () => Bfs.FindFewestStops(g, from, to),                                   // en az duraklı
                () => Bfs.FindFewestTransfers(g, from, to),                               // en az aktarmalı (BFS)
                () => Dijkstra.FindFastest(g, from, to,
                    allow: c => RouteResult.IsRail(c.Vehicle) || c.Vehicle == "Yürüme"),  // sadece raylı sistem
                () => Dijkstra.FindFastest(g, from, to,
                    allow: c => c.Vehicle != "Yürüme"),                                    // yürümesiz
                () => Dijkstra.FindFastest(g, from, to,
                    cost: c => c.Vehicle == "Vapur" ? c.DurationSec / 4 : c.DurationSec),  // vapuru cazip göster
            };
            var found = new RouteResult?[strategies.Length];
            Parallel.For(0, strategies.Length, i => found[i] = strategies[i]());
            foreach (var route in found)
                Add(route);

            if (candidates.Count == 0)
                return candidates;

            // Çok yavaş alternatifleri gösterme: en hızlıdan %50'den (en az 15 dk) fazla uzun rotalar elenir.
            // Örn. BFS durak sayısını azaltmak için Adalar vapuruyla 2 saatlik bir rota bulabilir.
            int fastest = candidates.Min(r => r.EstimatedMinutes);
            int limit = fastest + Math.Max(15, fastest / 2);
            candidates.RemoveAll(r => r.EstimatedMinutes > limit);

            // Her ölçütte en iyi rota: önce süreye, sonra ölçüte göre kararlı merge sort, ilk sıradaki.
            // (Merge sort kararlı olduğu için ölçütte eşitlik olursa daha hızlı olan kazanır.)
            // Seçilen ölçüt önce gelir. Bir rota birden çok ölçütte en iyiyse tek kartta toplanır.
            var byTime = Sorting.MergeSort(candidates, RouteCriteria.ByTime);
            var labelsOf = new Dictionary<RouteResult, List<string>>();
            var result = new List<RouteResult>();

            foreach (var (value, label) in RouteCriteria.All.OrderBy(c => c.Value != criterion))
            {
                var best = Sorting.MergeSort(byTime, RouteCriteria.For(value))[0];
                if (value == RouteCriterion.MostFerry && best.FerryMinutes == 0)
                    continue;   // vapurlu rota yok
                if (value == RouteCriterion.MostRail && best.RailPercent == 0)
                    continue;   // raylı sistem kullanan rota yok

                if (!labelsOf.TryGetValue(best, out var labels))
                {
                    labels = new List<string>();
                    labelsOf[best] = labels;
                    result.Add(best);
                }
                labels.Add(label);
            }

            foreach (var route in result)
                route.Label = string.Join(" · ", labelsOf[route]);

            AddAlternatives(g, from, to, result, limit);
            return result;
        }

        // Ceza yöntemi: gösterilen rotaların hatlarını pahalı göster, Dijkstra'yı tekrar çalıştır.
        // Dijkstra başka hatlardan giden bir rota bulursa alternatif olarak eklenir; bulduğu rotanın
        // hatları da cezalandırılır, bir sonraki deneme yine farklı bir yol arar.
        // Hat kapatılmıyor, sadece pahalılaşıyor: başka yol yoksa (ör. Adalar'a sadece vapur) yine kullanılabilir.
        private static void AddAlternatives(Graph g, string from, string to, List<RouteResult> shown, int limit)
        {
            var penalized = new HashSet<string>();
            var lineSets = shown.Select(LinesOf).ToList();
            foreach (var lines in lineSets)
                penalized.UnionWith(lines);

            int found = 0;
            for (int i = 0; i < MaxAlternativeTries && found < MaxAlternatives; i++)
            {
                var route = Dijkstra.FindFastest(g, from, to,
                    cost: c => penalized.Contains(c.Line) ? c.DurationSec * PenaltyFactor : c.DurationSec);
                if (route == null)
                    break;

                var lines = LinesOf(route);
                bool isNew = !lineSets.Any(s => s.SetEquals(lines));
                if (!isNew && lines.IsSubsetOf(penalized))
                    break;   // cezaya rağmen yine aynı hatlar: başka yol yok, tekrar denemek aynı sonucu verir

                penalized.UnionWith(lines);
                if (!isNew || route.EstimatedMinutes > limit)
                    continue;   // aynı hatlardan geçiyor ya da çok yavaş: gösterme, cezayla tekrar dene

                found++;
                route.Label = $"Alternatif {found}";
                shown.Add(route);
                lineSets.Add(lines);
            }
        }

        // Rotanın bindiği hatlar (yürüme hariç); iki rota aynı hatlardan geçiyorsa farklı sayılmaz
        private static HashSet<string> LinesOf(RouteResult route) =>
            route.Steps.Where(s => s.Vehicle != "Yürüme").Select(s => s.Line).ToHashSet();
    }
}
