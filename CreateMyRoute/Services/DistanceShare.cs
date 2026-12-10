// ============================================================
// DistanceShare.cs — bir sefer süresini duraklar arasına mesafeyle orantılı paylaştırmak
// İçindekiler:
//   - Shares: her durak arasının payı (toplamı 1)
//   - Cumulative: her durağa kadarki pay (ilk durak 0, son durak 1)
// ============================================================
// Resmî veride ara durak saatleri yok, yalnızca seferin toplam süresi var (İETT GTFS, bakanlığın Marmaray / M11
// açıklaması). Eskiden süre durak arası sayısına eşit bölünüyordu: ekspres otobüsün otoyolda durmadan gittiği 20 km'ye
// de 300 m'lik aralığa da aynı süre düşüyor, 20 km'ye 2 dk (564 km/sa) çıkıyordu.
// Kullanıcının kararı (Aralık 2026): süre durakların resmî konumları arasındaki kuş uçuşu mesafeyle orantılı bölünür.
// Toplam süre değişmez. Bir durağın konumu yoksa (ya da bütün duraklar aynı yerdeyse) eşit bölmeye dönülür.
namespace CreateMyRoute.Services
{
    public static class DistanceShare
    {
        // meters[i]: i. durakla i+1. durak arası mesafe (bilinmiyorsa null). Dönen dizinin toplamı 1.
        public static double[] Shares(IReadOnlyList<double?> meters)
        {
            int n = meters.Count;
            if (n == 0)
                return Array.Empty<double>();
            double total = meters.Sum(m => m ?? 0);
            if (meters.Any(m => m == null) || total <= 0)
                return Enumerable.Repeat(1.0 / n, n).ToArray();
            return meters.Select(m => m!.Value / total).ToArray();
        }

        // Her durağa kadarki pay: [0, ..., 1] (durak sayısı = meters.Count + 1)
        public static double[] Cumulative(IReadOnlyList<double?> meters)
        {
            var shares = Shares(meters);
            var result = new double[shares.Length + 1];
            for (int i = 0; i < shares.Length; i++)
                result[i + 1] = result[i] + shares[i];
            if (shares.Length > 0)
                result[^1] = 1;   // yuvarlama artığı kalmasın
            return result;
        }
    }
}
