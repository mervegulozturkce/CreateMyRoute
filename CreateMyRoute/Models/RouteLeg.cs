// ============================================================
// RouteLeg.cs — rotanın aynı hatla gidilen parçası (ekranda 'M2 ile A → B')
// ============================================================
// RouteLeg: rotanın aynı hatla gidilen parçası. Ekranda durak durak değil,
// "M2 ile Yenikapı → Taksim, 6 durak" diye göstermek için GetLegs() bunları oluşturur.

namespace CreateMyRoute.Models
{
    // Rotanın aynı hatla gidilen bir parçası: "Kadıköy → Ayrılık Çeşmesi, M4, 1 durak, 2 dk"
    public class RouteLeg
    {
        public string Vehicle { get; set; } = "";
        public string Line { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public int StopCount { get; set; }
        public int Seconds { get; set; }
        public int Minutes => Connection.Minutes(Seconds);
        // Parçadaki en az bir bağlantının süresi ortalama hızdan (SpeedLimits)
        public bool Estimated { get; set; }

        // Parçanın yola çıkıştan kaç saniye sonra başladığı (bekleme sonrası); bekleme hesaplanmamışsa null
        public int? StartSec { get; set; }

        // Bu parçanın aracına binerken durakta bekleme (yürüme parçasında ve beklemesi hesaplanmamış rotada null)
        public Boarding? Boarding { get; set; }
    }
}
