// ============================================================
// LowerBound.cs — A* için "hedefe en az kaç saniye kaldı" tahmini
// İçindekiler:
//   - Build: graftaki en yüksek hızı bulur (kuş uçuşu mesafe ÷ süre, bütün bağlantılarda)
//   - To: bir hedef için tahmin fonksiyonu (kuş uçuşu mesafe ÷ en yüksek hız)
//   - Meters: iki nokta arası kuş uçuşu mesafe (haversine)
// ============================================================
// A*, Dijkstra'nın sırasını "şimdiye kadarki süre + hedefe kalan sürenin tahmini" ile belirler; hedef yönündeki
// durumlar önce açılır, ters yöndekilerin çoğuna hiç girilmez.
// Doğru sonuç için tahmin gerçek kalan süreden hiçbir zaman büyük olmamalı. Bunun için bütün bağlantılar taranır,
// en hızlısı bulunur: hiçbir yolculuk kuş uçuşu mesafeyi bu hızdan hızlı gidemez (yol kuş uçuşundan kısa olamaz,
// beklemeler ve cezalar süreyi sadece uzatır). Ölçü elle seçilmez, verinin kendisinden çıkar.
// Konumu bilinmeyen durakta tahmin 0'dır (Dijkstra gibi davranır); bu yüzden tahmin her bağlantıda tutarlı
// olmayabilir, A* daha iyi yol bulunan durumu yeniden açar (Dijkstra.Search).
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    public sealed class LowerBound
    {
        private readonly IReadOnlyDictionary<string, (double Lat, double Lon)> _at;

        private LowerBound(IReadOnlyDictionary<string, (double Lat, double Lon)> at, double maxSpeed, Connection? fastest)
        {
            _at = at;
            MaxMetersPerSecond = maxSpeed;
            Fastest = fastest;
        }

        // Graftaki en yüksek hız (m/sn); tahmin bununla yapılır. Süresi 0 olan uzak bağlantı varsa sonsuz (tahmin hep 0)
        public double MaxMetersPerSecond { get; }

        // En yüksek hızın görüldüğü bağlantı (log / README için)
        public Connection? Fastest { get; }

        // cost: aramanın bağlantı maliyeti (null = süresi). Maliyeti süreden küçük gösteren arama (vapuru cazip gösterme)
        // kendi tahminini kurmalı; maliyeti büyüten arama (alternatif rotalar) süreye göre kurulanı kullanabilir.
        // Zaman: O(V + E), bellek: O(1) (konum sözlüğü dışarıdan)
        public static LowerBound Build(Graph graph, IReadOnlyDictionary<string, (double Lat, double Lon)> locations,
                                       Func<Connection, int>? cost = null)
        {
            double max = 0;
            Connection? fastest = null;
            foreach (var stop in graph.Stops)
            {
                if (!locations.TryGetValue(stop, out var a))
                    continue;
                foreach (var c in graph.GetNeighbors(stop))
                {
                    if (!locations.TryGetValue(c.To, out var b))
                        continue;
                    double meters = Meters(a, b);
                    int seconds = cost?.Invoke(c) ?? c.DurationSec;
                    double speed = seconds > 0 ? meters / seconds : meters > 0 ? double.PositiveInfinity : 0;
                    if (speed > max)
                    {
                        max = speed;
                        fastest = c;
                    }
                }
            }
            return new LowerBound(locations, max, fastest);
        }

        // Hedefe kalan sürenin alt sınırı (saniye). Durak ya da hedefin konumu bilinmiyorsa 0.
        // Aynı arama aynı durağı çok kez sorar: sonuçlar aramaya özel sözlükte tutulur.
        public Func<string, int> To(string target)
        {
            if (!_at.TryGetValue(target, out var t) || MaxMetersPerSecond <= 0 || double.IsPositiveInfinity(MaxMetersPerSecond))
                return _ => 0;
            var cache = new Dictionary<string, int>();
            return stop =>
            {
                if (cache.TryGetValue(stop, out int h))
                    return h;
                h = _at.TryGetValue(stop, out var p) ? (int)Math.Floor(Meters(p, t) / MaxMetersPerSecond) : 0;
                cache[stop] = h;
                return h;
            };
        }

        // Kuş uçuşu mesafe (metre), haversine. Üçgen eşitsizliğine uyar: A→C ≤ A→B + B→C
        public static double Meters((double Lat, double Lon) a, (double Lat, double Lon) b)
        {
            const double EarthRadius = 6371000;
            double dLat = Rad(b.Lat - a.Lat), dLon = Rad(b.Lon - a.Lon);
            double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(Rad(a.Lat)) * Math.Cos(Rad(b.Lat)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * EarthRadius * Math.Asin(Math.Min(1, Math.Sqrt(h)));
        }

        private static double Rad(double degrees) => degrees * Math.PI / 180;
    }
}
