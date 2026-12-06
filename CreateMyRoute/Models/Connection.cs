// ============================================================
// Connection.cs — iki durak arasındaki tek bağlantı (grafın kenarı)
// İçindekiler:
//   - From, To, Vehicle (araç türü), Line (hat), DurationSec (süre, saniye)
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

        public static int Seconds(double minutes) => (int)Math.Round(minutes * 60);

        // Ekranda gösterilecek dakika (en yakın tam dakika)
        public static int Minutes(int seconds) => (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero);
    }
}
