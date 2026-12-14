// ============================================================
// RoutePlanner.cs — bir yolculuk için rota seçeneklerini hazırlar
// İçindekiler:
//   - Plan: farklı stratejilerle (Dijkstra, BFS, sadece raylı, yürümesiz, vapurlu) aday rotalar, her ölçütte en iyisi (MergeSort)
//   - AddAlternatives: ceza yöntemiyle farklı hatlardan giden alternatif rotalar
//   - Timed: rotanın durakta beklemelerini yola çıkış saatine göre hesaplar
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
    // locations: durak konumları (A* tahmini); null ya da boşsa stratejiler Dijkstra ile çalışır
    public class RoutePlanner(Graph graph, StopLocations? locations = null)
    {
        // Alternatif rotalar: en fazla kaç tane gösterilsin, en fazla kaç kez denensin
        private const int MaxAlternatives = 2;
        private const int MaxAlternativeTries = 4;

        // Gösterilen rotaların hatları Dijkstra'ya bu kat pahalı gösterilir (sadece seçim için; ekrandaki süre gerçek süre)
        private const int PenaltyFactor = 2;

        // network: kapanışlar uygulanmış graf (null = asıl graf)
        // departures: durakta bekleme için sefer saatleri (null = bekleme yok); startClock: yola çıkış saati (gece yarısından saniye)
        // points: network'e bu arama için eklenmiş adres / koordinat noktalarının konumu (A* tahmini için)
        // alternatives: false = ceza yöntemiyle alternatif aranmaz (gezi parçaları gibi yalnızca ilk kartın gerektiği yerde)
        public List<RouteResult> Plan(string from, string to, RouteCriterion criterion, Graph? network = null,
                                      IDepartures? departures = null, int startClock = 0,
                                      IReadOnlyDictionary<string, (double Lat, double Lon)>? points = null,
                                      bool alternatives = true)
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

            // A* tahmini: bu aramanın grafındaki (kapanış, trafik uygulanmış) en yüksek hızla. Vapuru ucuz gösteren strateji
            // maliyeti süreden küçülttüğü için kendi tahminini kurar; diğerleri maliyeti sadece büyütür, ortak tahmin yeter.
            // Sefer saati bilinen hatta süre binilen seferin kendisinden gelir: tahmin en kısa seferle kurulur.
            var at = locations?.All;
            if (at != null && points is { Count: > 0 })
            {
                var merged = new Dictionary<string, (double Lat, double Lon)>(at);
                foreach (var (name, p) in points)
                    merged[name] = p;
                at = merged;
            }
            Func<Connection, int> cheapFerry = c => c.Vehicle == "Vapur" ? c.DurationSec / 4 : c.DurationSec;
            // En kısa sefer süresi açılışta bulunmuşsa (MinRideSec) o, yoksa tarifeden sorulur
            // Karayolunda sonraki saatlerin trafiği daha hafif olabilir: en küçük trafik katsayısıyla (MinTraffic)
            Func<Connection, int>? shortest = departures == null ? null
                : c =>
                {
                    int s = Math.Min(c.DurationSec, c.SecondsFor(c.MinRideSec >= 0 ? c.MinRideSec : departures.MinRide(c)));
                    return RouteResult.IsRoad(c.Vehicle) && departures.MinTraffic < 1 ? (int)Math.Floor(s * departures.MinTraffic) : s;
                };
            var bound = at is { Count: > 0 } ? LowerBound.Build(g, at, shortest) : null;
            var ferryBound = at is { Count: > 0 } ? LowerBound.Build(g, at, cheapFerry) : null;

            RouteResult? Fastest(int penalty = 0, Func<Connection, bool>? allow = null, Func<Connection, int>? cost = null,
                                 LowerBound? estimate = null) =>
                Dijkstra.FindFastest(g, from, to, penalty, allow, cost, departures, startClock, estimate ?? bound);

            // Farklı stratejilerle aday rotalar. Birbirinden bağımsızlar (graf sadece okunur): aynı anda çalışırlar,
            // sonuçlar yine bu sırayla eklenir (aynı rotayı iki strateji bulursa öndeki kalır)
            var strategies = new Func<RouteResult?>[]
            {
                () => Fastest(),                                                                     // en hızlı
                () => Fastest(penalty: 20),                                                          // az aktarmalı
                () => Fastest(penalty: 60),                                                          // en az aktarmalı
                () => Bfs.FindFewestStops(g, from, to),                                              // en az duraklı
                () => Bfs.FindFewestTransfers(g, from, to),                                          // en az aktarmalı (BFS)
                () => Fastest(allow: c => RouteResult.IsRail(c.Vehicle) || c.Vehicle == "Yürüme"),  // sadece raylı sistem
                () => Fastest(allow: c => c.Vehicle != "Yürüme"),                                    // yürümesiz
                () => Fastest(cost: cheapFerry, estimate: ferryBound),                               // vapuru cazip göster
            };
            var found = new RouteResult?[strategies.Length];
            Parallel.For(0, strategies.Length, i => found[i] = strategies[i]());
            foreach (var route in found)
                if (Timed(route, departures, startClock))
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

            if (alternatives)
                AddAlternatives(g, from, to, result, limit, departures, startClock, bound);
            return result;
        }

        // Ceza yöntemi: gösterilen rotaların hatlarını pahalı göster, Dijkstra'yı tekrar çalıştır.
        // Dijkstra başka hatlardan giden bir rota bulursa alternatif olarak eklenir; bulduğu rotanın
        // hatları da cezalandırılır, bir sonraki deneme yine farklı bir yol arar.
        // Hat kapatılmıyor, sadece pahalılaşıyor: başka yol yoksa (ör. Adalar'a sadece vapur) yine kullanılabilir.
        // bound: süreye göre kurulan A* tahmini (ceza maliyeti sadece büyütür, tahmin geçerli kalır)
        private static void AddAlternatives(Graph g, string from, string to, List<RouteResult> shown, int limit,
                                            IDepartures? departures, int startClock, LowerBound? bound)
        {
            var penalized = new HashSet<string>();
            var lineSets = shown.Select(LinesOf).ToList();
            foreach (var lines in lineSets)
                penalized.UnionWith(lines);

            int found = 0;
            for (int i = 0; i < MaxAlternativeTries && found < MaxAlternatives; i++)
            {
                var route = Dijkstra.FindFastest(g, from, to,
                    cost: c => penalized.Contains(c.Line) ? c.DurationSec * PenaltyFactor : c.DurationSec,
                    departures: departures, startClock: startClock, estimate: bound);
                if (route == null || !Timed(route, departures, startClock))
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

        // Rotanın beklemeleri gerçek saatle (tercih cezası / cost'suz) hesaplanır. O saatte seferi kalmayan hatla giden
        // rota (BFS bekleme bilmez) false: gösterilmez
        private static bool Timed(RouteResult? route, IDepartures? departures, int startClock) =>
            route == null || departures == null || route.Schedule(departures, startClock);

        // Rotanın bindiği hatlar (yürüme hariç); iki rota aynı hatlardan geçiyorsa farklı sayılmaz
        private static HashSet<string> LinesOf(RouteResult route) =>
            route.Steps.Where(s => s.Vehicle != "Yürüme").Select(s => s.Line).ToHashSet();
    }
}
