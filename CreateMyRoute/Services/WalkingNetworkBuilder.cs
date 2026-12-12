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
    // Implausible: ORS süresi gerçekçi olmadığı için eklenmeyenler (OrsTime.IsImplausible)
    public record WalkUpdate(int Links, int Asked, List<string> Removed, int Implausible = 0)
    {
        public static readonly WalkUpdate None = new(0, 0, new());
    }

    public static class WalkingNetworkBuilder
    {
        public const string Vehicle = "Yürüme";

        // Kullanıcının kararı: en fazla 10 dakikalık yürüyüş aktarma sayılır
        public const int MaxWalkSeconds = 10 * 60;

        // Kullanıcının kararı (Aralık 2026): yürüme hızı her yerde 4 km/sa, bundan hızlı yürüme yok. ORS'un yaya profili
        // 5 km/sa ile hesaplıyor; süre ORS'un yol mesafesinden bu hızla yeniden hesaplanır (mesafe yoksa süre 5/4 ile çarpılır).
        public const double WalkKmh = 4;
        private const double OrsWalkKmh = 5;

        // Bu kadar kuş uçuşu uzaktaki çift sorulmaz: 10 dk'da yürünebilecek yol (~670 m, 4 km/sa ile)
        // kuş uçuşundan kısa olamaz; durağın yola oturtulmasındaki kaymaya pay bırakıldı (5 km/sa'te 1000 m idi)
        public const double CandidateMeters = 800;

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

        // ORS cevabından 4 km/sa ile yürüme süresi (saniye): yol mesafesi varsa ondan, yoksa ORS'un 5 km/sa süresinden
        public static double Seconds(OrsTime walk, double orsSeconds) =>
            walk.Meters is double meters ? meters / (WalkKmh / 3.6) : orsSeconds * OrsWalkKmh / WalkKmh;

        // walks: ORS'nin cevapları (OrsMatrixService.GetAsync). Eski yürüme bağlantıları her durumda silinir:
        // süreleri elle yazılmıştı (tahmin), yerine yalnızca ORS'nin süresi konur.
        public static WalkUpdate Apply(Graph graph, IReadOnlyDictionary<(StationPoint From, StationPoint To), OrsTime> walks)
        {
            var old = graph.Stops.SelectMany(s => graph.GetNeighbors(s)).Where(c => c.Vehicle == Vehicle)
                .Select(c => (c.From, c.To)).ToList();
            graph.RemoveVehicle(Vehicle);

            var added = new HashSet<(string, string)>();
            int implausible = 0;
            foreach (var ((from, to), walk) in walks)
            {
                // Aynı ada bağlanan iki nokta (M2 ve Marmaray "Yenikapı") arasında yürüme durağın kendisine döner: eklenmez
                // (istasyon içi aktarma yürüyüşü bekleme satırında ayrıca hesaplanır)
                if (walk.Seconds is not double ors || from.Name == to.Name || !graph.HasStop(from.Name) || !graph.HasStop(to.Name))
                    continue;
                double sec = Seconds(walk, ors);
                if (sec > MaxWalkSeconds)
                    continue;
                if (walk.IsImplausible(from, to))
                {
                    implausible++;
                    continue;
                }
                if (!added.Add((from.Name, to.Name)))
                    continue;
                graph.AddDirected(new Connection
                {
                    From = from.Name, To = to.Name, Vehicle = Vehicle, Line = "",
                    DurationSec = Math.Max(1, (int)Math.Ceiling(sec))   // yukarı: 4 km/sa aşılmasın
                });
            }

            var removed = old.Where(o => string.CompareOrdinal(o.From, o.To) < 0 && !added.Contains(o) && !added.Contains((o.To, o.From)))
                .Select(o => $"{o.From} – {o.To}").ToList();
            return new WalkUpdate(added.Count, walks.Count, removed, implausible);
        }
    }
}
