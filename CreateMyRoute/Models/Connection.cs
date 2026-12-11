// ============================================================
// Connection.cs — iki durak arasındaki tek bağlantı (grafın kenarı)
// İçindekiler:
//   - From, To, Vehicle (araç türü), Line (hat), DurationSec (süre, saniye), Estimated (süre tahmini mi)
//   - TrafficFactor: anlık trafik katsayısı (Graph.WithTraffic); seferin kendi süresine de uygulanır
//   - MinRideSec: bütün tarife günlerinde bu bağlantıdaki en kısa sefer süresi (A* tahmini; açılışta bir kez)
//   - SecondsFor: binilen seferin süresinden bu bağlantının süresi
//   - Seconds / Minutes: dakika ↔ saniye çevirme
// ============================================================
//iki durak arasındaki tek bir bağlantı.
//Grafın kenarı (edge). Projenin en temel veri parçası.
namespace CreateMyRoute.Models
{
    // İki durak arasındaki tek bir bağlantı (metro, vapur, otobüs...)
    public class Connection
    {
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string Vehicle { get; set; } = "";   // Metro, Vapur, Tramvay...
        public string Line { get; set; } = "";      // M4, T1, Marmaray...
        // Süre saniye olarak tutulur: istasyon arası 2,36 dk gibi kesirli süreler dakikaya yuvarlanınca
        // hat boyunca hata birikir (M4: 22 × 2 dk = 44 dk, resmî süre 52 dk). Ekranda dakika gösterilir.
        public int DurationSec { get; set; }
        // Süre kaynaktan değil, ortalama hızdan hesaplandı (SpeedLimits); ekranda "tahmini" yazılır
        public bool Estimated { get; set; }
        // DurationSec'e uygulanmış anlık trafik katsayısı (1: trafik yok / bilinmiyor)
        public double TrafficFactor { get; set; } = 1;
        // Bütün tarife günlerinin seferlerinde bu bağlantının en kısa süresi (0: seferi bilinmiyor, -1: hesaplanmadı).
        // A* tahmini her aramada bütün bağlantılara bakar; tarifeden aramak yerine açılışta bir kez bulunur (Program.cs)
        public int MinRideSec { get; set; } = -1;

        // Seferin bu bağlantıdaki tarife süresi biliniyorsa (ride > 0) onun trafikle çarpımı, yoksa ortalama süre.
        // Süresi konumla tutmadığı için tahminle verilmiş bağlantıda (Estimated) seferin süresi kullanılmaz.
        public int SecondsFor(int ride) =>
            ride > 0 && !Estimated ? Math.Max(1, (int)Math.Round(ride * TrafficFactor)) : DurationSec;

        public static int Seconds(double minutes) => (int)Math.Round(minutes * 60);

        // Ekranda gösterilecek dakika (en yakın tam dakika)
        public static int Minutes(int seconds) => (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);
    }
}
