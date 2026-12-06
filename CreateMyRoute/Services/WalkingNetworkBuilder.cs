// ============================================================
// WalkingNetworkBuilder.cs — duraklar arasına yürüme bağlantıları (aktarma)
// İçindekiler:
//   - MaxWalkSeconds: en uzun yürüme bağlantısı (kullanıcının kararı: 10 dk)
//   - Candidates: kuş uçuşu yakın durak çiftleri (ORS'ye sorulacaklar)
//   - Apply: elle yazılmış eski yürüme bağlantıları silinir, ORS'nin süresi 10 dk'yı geçmeyen çiftler eklenir
// ============================================================
// Süre her zaman ORS'nin gerçek yaya yolu süresi; kuş uçuşu mesafe sadece "sormaya değer mi" süzgeci.
// İki yön ayrı sorulur ve ayrı eklenir (yol tek yönlü olabilir). Konumu bilinmeyen durağa (vapur iskelesi gibi)
// yürüme bağlantısı eklenmez.
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Removed: eski (elle yazılmış) yürüme bağlantılarından yerine ORS'den bağlantı gelmeyenler
    public record WalkUpdate(int Links, int Asked, List<string> Removed)
    {
        public static readonly WalkUpdate None = new(0, 0, new());
    }

    public static class WalkingNetworkBuilder
    {
        public const string Vehicle = "Yürüme";

        // Kullanıcının kararı: en fazla 10 dakikalık yürüyüş aktarma sayılır
        public const int MaxWalkSeconds = 10 * 60;

        // Bu kadar kuş uçuşu uzaktaki çift sorulmaz: 10 dk'da yürünebilecek yol (~830 m, ORS'nin 5 km/sa hızıyla)
        // kuş uçuşundan kısa olamaz; durağın yola oturtulmasındaki kaymaya pay bırakıldı
        public const double CandidateMeters = 1000;

        // Konumu bilinen her durak çifti (iki yön), kuş uçuşu CandidateMeters'tan yakınsa. Izgarayla: O(n · komşu)
        public static List<(StationPoint From, StationPoint To)> Candidates(IReadOnlyDictionary<string, StationPoint> locations)
        {
            const double cell = 0.01;   // ~1,1 km (enlem), ~0,85 km (boylam): komşu 3×3 hücreye bakmak yeter
            var grid = locations.Values.GroupBy(p => (X: (int)Math.Floor(p.Lat / cell), Y: (int)Math.Floor(p.Lon / cell)))
                .ToDictionary(g => g.Key, g => g.ToList());

            var pairs = new List<(StationPoint, StationPoint)>();
            foreach (var ((x, y), points) in grid)
                foreach (var a in points)
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -2; dy <= 2; dy++)
                            if (grid.TryGetValue((x + dx, y + dy), out var near))
                                foreach (var b in near)
                                    if (a.Name != b.Name && a.MetersTo(b) <= CandidateMeters)
                                        pairs.Add((a, b));
            return pairs;
        }

        // walks: ORS'nin cevapları (OrsMatrixService.GetAsync). Eski yürüme bağlantıları her durumda silinir:
        // süreleri elle yazılmıştı (tahmin), yerine yalnızca ORS'nin süresi konur.
        public static WalkUpdate Apply(Graph graph, IReadOnlyDictionary<(StationPoint From, StationPoint To), OrsTime> walks)
        {
            var old = graph.Stops.SelectMany(s => graph.GetNeighbors(s)).Where(c => c.Vehicle == Vehicle)
                .Select(c => (c.From, c.To)).ToList();
            graph.RemoveVehicle(Vehicle);

            var added = new HashSet<(string, string)>();
            foreach (var ((from, to), walk) in walks)
            {
                if (walk.Seconds is not double sec || sec > MaxWalkSeconds || !graph.HasStop(from.Name) || !graph.HasStop(to.Name))
                    continue;
                if (!added.Add((from.Name, to.Name)))
                    continue;
                graph.AddDirected(new Connection
                {
                    From = from.Name, To = to.Name, Vehicle = Vehicle, Line = "",
                    DurationSec = Math.Max(1, (int)Math.Round(sec))
                });
            }

            var removed = old.Where(o => string.CompareOrdinal(o.From, o.To) < 0 && !added.Contains(o) && !added.Contains((o.To, o.From)))
                .Select(o => $"{o.From} – {o.To}").ToList();
            return new WalkUpdate(added.Count, walks.Count, removed);
        }
    }
}
