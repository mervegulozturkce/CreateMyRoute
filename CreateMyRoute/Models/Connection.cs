// ============================================================
// Connection.cs — iki durak arasındaki tek bağlantı (grafın kenarı)
// İçindekiler:
//   - From, To, Vehicle (araç türü), Line (hat), DurationMin (süre)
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
        public int DurationMin { get; set; }
    }
}
