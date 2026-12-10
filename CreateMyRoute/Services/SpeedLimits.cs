// ============================================================
// SpeedLimits.cs — imkânsız hızlı görünen bağlantılara ortalama hızla süre
// İçindekiler:
//   - Limits: araç türüne göre en yüksek gerçekçi hız; Capped: sınırı aşan bağlantının sınır hızıyla hesaplandığı araçlar
//   - Apply: durak konumları arası kuş uçuşu mesafeyi bu hızdan hızlı geçen bağlantıların süresi
//     mesafe ÷ (sınır hızı ya da o aracın ortalama hızı) olur ve "tahmini" işaretlenir
// ============================================================
// Neden: grafta bir durağın konumu, birleştirilen aynı adlı durakların ortası; süre ise İETT / ORS'tan durağın kendi
// noktasına göre geliyor. İki ayrı durak gerçekte yan yanayken grup ortaları yüzlerce metre ötede kalınca 241 m'ye 2 sn
// (434 km/sa) gibi süreler çıkıyordu; yürümede de ORS noktayı yola oturturken 20 m'ye 2 sn gibi süreler veriyor.
// Kullanıcının kararı (Aralık 2026): süre birebir doğru olmasa da gerçeğe yakın olsun; sınırdan hızlı görünen bağlantıya
// o aracın ortalama hızıyla süre verilir.
// Sınırlar (kullanıcının kararları, Aralık 2026):
//   - Yürüme: en fazla 4 km/sa (yürüme hızı her yerde 4 km/sa; WalkingNetworkBuilder.WalkKmh).
//   - Minibüs, taksi dolmuş: en fazla 15 km/sa (resmî süre yok, ORS araba süresi). Bunlarda ve yürümede sınırı aşan
//     bağlantının süresi sınır hızıyla verilir (Capped).
//   - Otobüs, metrobüs: 100 km/sa. Süre İETT'nin resmî tarifesinden, binilen seferin kendi süresiyle gelir; yalnızca
//     imkânsız olanlar düzeltilir (kullanıcının kararı: önce 15 km/sa denendi, resmî sürelerin ~%97'sini değiştirdiği
//     için otobüste resmî sefer süresine dönüldü). Karayolları Trafik Yönetmeliği 100. madde, otoyolda minibüs ve otobüs (resmî metnin
//     güncel hâline ulaşılamadı; ikincil kaynaklar bu değerde birleşiyor). Aşan bağlantıya o aracın ortalama hızı verilir:
//     sınırı aşmayan bağlantıların toplam kuş uçuşu mesafesi ÷ toplam süresi.
// Hız kuş uçuşu mesafeyle ölçülür; gerçek yol daha uzun olduğu için yoldaki hız biraz daha yüksektir.
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Fixed: süresi yeniden verilen bağlantı sayısı; LimitKmh: aşılan sınır; AverageKmh: kullanılan hız (sınır ya da ortalama)
    public record SpeedFix(string Vehicle, int Fixed, double LimitKmh, double AverageKmh);

    public static class SpeedLimits
    {
        public static readonly IReadOnlyDictionary<string, double> Limits = new Dictionary<string, double>
        {
            ["Minibüs"] = 15, ["Dolmuş"] = 15, ["Otobüs"] = 100, ["Metrobüs"] = 100,
            [WalkingNetworkBuilder.Vehicle] = WalkingNetworkBuilder.WalkKmh
        };
        public static readonly IReadOnlySet<string> Capped = new HashSet<string> { "Minibüs", "Dolmuş", WalkingNetworkBuilder.Vehicle };

        public static List<SpeedFix> Apply(Graph graph, IReadOnlyDictionary<string, (double Lat, double Lon)> locations)
        {
            var result = new List<SpeedFix>();
            var located = graph.Stops.SelectMany(graph.GetNeighbors)
                .Where(c => Limits.ContainsKey(c.Vehicle) && c.DurationSec > 0
                            && locations.ContainsKey(c.From) && locations.ContainsKey(c.To))
                .Select(c => (Link: c, Meters: LowerBound.Meters(locations[c.From], locations[c.To])))
                .ToList();
            foreach (var vehicle in located.GroupBy(x => x.Link.Vehicle))
            {
                double limit = Limits[vehicle.Key];
                var tooFast = vehicle.Where(x => x.Meters / x.Link.DurationSec * 3.6 > limit).ToList();
                var normal = vehicle.Except(tooFast).ToList();
                double seconds = normal.Sum(x => (double)x.Link.DurationSec);
                if (tooFast.Count == 0 || seconds <= 0)
                    continue;
                double metersPerSecond = Capped.Contains(vehicle.Key) ? limit / 3.6 : normal.Sum(x => x.Meters) / seconds;
                foreach (var (link, meters) in tooFast)
                {
                    link.DurationSec = Math.Max(1, (int)Math.Ceiling(meters / metersPerSecond));   // yukarı: sınır aşılmasın
                    link.Estimated = true;
                }
                result.Add(new SpeedFix(vehicle.Key, tooFast.Count, limit, metersPerSecond * 3.6));
            }
            return result;
        }
    }
}
