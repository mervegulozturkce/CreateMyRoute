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

            // Farklı stratejilerle aday rotalar
            Add(Dijkstra.FindFastest(g, from, to));                                 // en hızlı
            Add(Dijkstra.FindFastest(g, from, to, transferPenaltyMin: 20));         // az aktarmalı
            Add(Dijkstra.FindFastest(g, from, to, transferPenaltyMin: 60));         // en az aktarmalı
            Add(Bfs.FindFewestStops(g, from, to));                                  // en az duraklı
            Add(Bfs.FindFewestTransfers(g, from, to));                              // en az aktarmalı (BFS)
            Add(Dijkstra.FindFastest(g, from, to,
                allow: c => RouteResult.IsRail(c.Vehicle) || c.Vehicle == "Yürüme"));   // sadece raylı sistem
            Add(Dijkstra.FindFastest(g, from, to,
                allow: c => c.Vehicle != "Yürüme"));                                     // yürümesiz
            Add(Dijkstra.FindFastest(g, from, to,
                cost: c => c.Vehicle == "Vapur" ? c.DurationMin / 4 : c.DurationMin));   // vapuru cazip göster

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
            return result;
        }
    }
}
