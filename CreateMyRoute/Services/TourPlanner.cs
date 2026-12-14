// ============================================================
// TourPlanner.cs — gezi planı
// İçindekiler:
//   - FindCandidates: yola yakın gezi yerlerini önerir (Dijkstra.AllTimesFrom + MergeSort)
//   - OneBranchPerChain: zincirin yalnızca yola en yakın şubesi
//   - PlanTour: seçilen yerlere en kısa sırayla uğrayan rota (BestOrder)
//   - RouteBetween: iki nokta arası rota (verilmişse seçilen ölçüte göre, yoksa en hızlı)
// ============================================================
// TourPlanner: güzergâha yakın gezi yerlerini önerir ve seçilen yerlere
// en kısa sırayla uğrayan gezi rotasını kurar. Süreleri saklamaz, her aramada hesaplar.

using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // "Gezerek git": başlangıçla varış arasında uğranacak yerleri önerir ve gezi rotasını kurar
    public class TourPlanner(Graph graph, PlaceStore places)
    {
        public const int MaxPlaces = 5;

        // Yolu bundan fazla uzatan yerler önerilmez (her kategoride 5 yer olsun diye uzak yerler gelmesin)
        public const int MaxDetourMinutes = 20;

        // Seçilen kategorilerden, güzergâha en az sapma ekleyen yerler (kategori başına en fazla perCategory tane).
        // Sapma = (başlangıç → yer) + (yer → varış) − (başlangıç → varış)
        // İki Dijkstra (başlangıçtan ve varıştan bütün duraklara) yeter: O(E log E) + yerleri sıralamak O(n log n)
        // departures / startClock: durakta bekleme (RoutePlanner.Plan ile aynı). Varıştan geriye arama da yola çıkış
        // saatiyle yapılır (yaklaşık: öneri sıralaması için)
        public Dictionary<string, List<PlaceCandidate>> FindCandidates(string from, string to, IEnumerable<string> categories, int perCategory = 5,
                                                                       Graph? network = null, IDepartures? departures = null, int startClock = 0)
        {
            var g = network ?? graph;
            var fromTimes = Dijkstra.AllTimesFrom(g, from, departures: departures, startClock: startClock);
            var toTimes = Dijkstra.AllTimesFrom(g, to, departures: departures, startClock: startClock);   // graf iki yönlü: varıştan yere = yerden varışa
            int direct = fromTimes.GetValueOrDefault(to);

            var result = new Dictionary<string, List<PlaceCandidate>>();
            foreach (var category in categories)
            {
                var candidates = new List<PlaceCandidate>();
                foreach (var place in places.All)
                {
                    if (place.Category != category)
                        continue;
                    if (!fromTimes.TryGetValue(place.Stop, out int a) || !toTimes.TryGetValue(place.Stop, out int b))
                        continue;   // bu yere ulaşılamıyor

                    int detour = Math.Max(0, a + b - direct);
                    if (detour > MaxDetourMinutes)
                        continue;   // yoldan çok sapıyor, önerme

                    candidates.Add(new PlaceCandidate(place, detour, a));
                }

                var sorted = Sorting.MergeSort(candidates, (x, y) => x.DetourMinutes.CompareTo(y.DetourMinutes));
                result[category] = OneBranchPerChain(sorted).Take(perCategory).ToList();
            }
            return result;
        }

        // Sapmaya göre sıralı listede her zincirin yalnızca ilk (yola en yakın) şubesi kalır; zincir olmayan yerler kalır
        internal static IEnumerable<PlaceCandidate> OneBranchPerChain(IEnumerable<PlaceCandidate> sorted)
        {
            var seen = new HashSet<string>();
            foreach (var c in sorted)
                if (c.Place.Chain == null || seen.Add(c.Place.Chain))
                    yield return c;
        }

        // Seçilen yerlere en kısa toplam yolu verecek sırayla uğrayan gezi
        // Sıra seçimi için süre tablosu yola çıkış saatindeki beklemelerle hesaplanır (yaklaşık); seçilen sıradaki
        // her parçanın rotası ise o parçaya başlanan saatle (önceki parçalar + gezi süreleri) kurulur.
        // legRoute: parçanın rotasını kuran (nereden, nereye, saat): kullanıcının seçtiği ölçüte göre (vapurlu, az aktarmalı...)
        // RoutePlanner.Plan'ın ilk kartı. null ya da rota bulamazsa en hızlı rota.
        public TourResult? PlanTour(string from, string to, List<Place> selected, Graph? network = null,
                                    IDepartures? departures = null, int startClock = 0,
                                    Func<string, string, int, RouteResult?>? legRoute = null)
        {
            var g = network ?? graph;
            if (selected.Count == 0 || selected.Count > MaxPlaces)
                return null;

            // Noktalar: 0 = başlangıç, 1..k = yerlerin durakları, k+1 = varış
            var points = new List<string> { from };
            points.AddRange(selected.Select(p => p.Stop));
            points.Add(to);

            // Süre tablosu: k+1 kez Dijkstra (başlangıçtan ve her yerden). Yalnızca BestOrder'ın kullandığı ileri yönler
            // gerekir: başlangıç → yer, yer → yer, yer → varış. Geri dönüşler (yer → başlangıç, varış → bir yer) aranmaz:
            // başlangıç ya da varış adres / konum noktasıysa (📍) yürüme bağlantısı tek yönlüdür, o yönde yol yoktur
            int n = points.Count;
            int end = n - 1;
            var times = new int[n, n];
            for (int i = 0; i < end; i++)
            {
                var fromHere = Dijkstra.AllTimesFrom(g, points[i], departures: departures, startClock: startClock);
                for (int j = 1; j < n; j++)
                {
                    if (j == i || (i == 0 && j == end))
                        continue;   // kendisi; başlangıçtan doğrudan varışa (yerlere uğramadan) gezi değil
                    if (!fromHere.TryGetValue(points[j], out int t))
                        return null;   // gereken bir yöne ulaşılamıyor
                    times[i, j] = t;
                }
            }

            int[] order = BestOrder.Find(times, selected.Count);

            // Sıraya göre parça parça gerçek rotaları kur
            var tour = new TourResult();
            string current = from;
            int clock = startClock;
            foreach (int index in order)
            {
                var place = selected[index - 1];
                var route = RouteBetween(g, current, place.Stop, departures, clock, legRoute);
                tour.Legs.Add(new TourLeg(route, place));
                clock += route.EstimatedSeconds + place.VisitMinutes * 60;
                current = place.Stop;
            }
            tour.Legs.Add(new TourLeg(RouteBetween(g, current, to, departures, clock, legRoute), null));
            return tour;
        }

        // Aynı duraktaki iki yer arasında (örn. Ayasofya → Sultanahmet Camii) ulaşım gerekmez: boş rota
        private static RouteResult RouteBetween(Graph g, string a, string b, IDepartures? departures, int clock,
                                                Func<string, string, int, RouteResult?>? legRoute)
        {
            if (a != b && legRoute?.Invoke(a, b, clock) is { } chosen)
                return chosen;   // Plan rotayı o saatle zaten zamanlıyor
            var route = Dijkstra.FindFastest(g, a, b, departures: departures, startClock: clock) ?? new RouteResult();
            if (departures != null)
                route.Schedule(departures, clock);
            return route;
        }
    }
}
