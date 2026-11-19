using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Aynı yolculuk için farklı stratejilerle aday rotalar üretir, seçilen ölçüte göre sıralar
    public class RoutePlanner(Graph graph)
    {
        public List<RouteResult> Plan(string from, string to, RouteCriterion criterion)
        {
            var candidates = new List<RouteResult>();
            var seen = new HashSet<string>();

            void Add(string label, RouteResult? route)
            {
                if (route == null || route.Steps.Count == 0)
                    return;
                if (!seen.Add(route.Signature))
                    return;   // aynı rotayı daha önce başka bir strateji buldu

                route.Label = label;
                candidates.Add(route);
            }

            Add("En hızlı", Dijkstra.FindFastest(graph, from, to));
            Add("Aktarmaya aldırmayan", Dijkstra.FindFastest(graph, from, to, transferPenaltyMin: 0));
            Add("Az aktarmalı", Dijkstra.FindFastest(graph, from, to, transferPenaltyMin: 20));
            Add("En az aktarmalı", Dijkstra.FindFastest(graph, from, to, transferPenaltyMin: 60));
            Add("En az duraklı", Bfs.FindFewestStops(graph, from, to));
            Add("Sadece raylı sistem", Dijkstra.FindFastest(graph, from, to,
                allow: c => RouteResult.IsRail(c.Vehicle) || c.Vehicle == "Yürüme"));
            Add("Yürümesiz", Dijkstra.FindFastest(graph, from, to,
                allow: c => c.Vehicle != "Yürüme"));
            Add("Manzaralı (vapurlu)", Dijkstra.FindFastest(graph, from, to,
                cost: c => c.Vehicle == "Vapur" ? c.DurationMin / 4 : c.DurationMin));   // vapuru cazip göster

            // İki geçişli kararlı sıralama: önce süreye, sonra seçilen ölçüte göre.
            // Merge sort kararlı olduğu için ölçütte eşit kalan rotalar süre sırasını korur.
            var byTime = Sorting.MergeSort(candidates, RouteCriteria.ByTime);
            return Sorting.MergeSort(byTime, RouteCriteria.For(criterion));
        }
    }
}
