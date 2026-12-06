// ============================================================
// RouteResult.cs — bulunan bir rota ve ekranda gösterilen bilgileri
// İçindekiler:
//   - Steps: rotanın bağlantıları; süre, aktarma, durak, yürüme, vapur, raylı yüzde hesapları
//   - IsRail / IsRoad: raylı sistem mi, trafiğe takılan araç mı
//   - GetLegs: rotayı hat hat parçalara böler
//   - Signature: aynı rotayı iki kez göstermemek için imza
// ============================================================
//bulunan bir rotanın kendisi. Algoritma bir yol bulunca sonucu bu sınıfa koyar; sayfa da ekranda gösterdiği her şeyi buradan alır.

namespace CreateMyRoute.Models
{
    // Bulunan bir rota: sırayla binilen bağlantılar
    public class RouteResult
    {
        // Aktarma başına tahmini yürüme + bekleme süresi
        public const int TransferMinutes = 5;

        private static readonly HashSet<string> RailVehicles = new() { "Metro", "Marmaray", "Tramvay", "Füniküler", "Teleferik" };
        private static readonly HashSet<string> RoadVehicles = new() { "Otobüs", "Minibüs", "Dolmuş" };

        public List<Connection> Steps { get; } = new();

        // Rotayı hangi strateji buldu ("En hızlı", "Sadece raylı sistem"...)
        public string Label { get; set; } = "";

        public int StopCount => Steps.Count;

        // Sadece araçta / yolda geçen süre
        public int TotalSeconds => Steps.Sum(s => s.DurationSec);
        public int TotalMinutes => Connection.Minutes(TotalSeconds);

        // Aktarmalarda geçen süre de eklenmiş, gerçeğe yakın toplam (Dijkstra'nın en küçüklediği değer)
        public int EstimatedSeconds => TotalSeconds + TransferCount * TransferMinutes * 60;
        public int EstimatedMinutes => Connection.Minutes(EstimatedSeconds);

        // Aktarma = araçtan inip farklı hatta bir araca binmek. Yürüme hat sayılmaz
        // (Dijkstra'daki ceza kuralıyla aynı): M2 → yürü → T1 = 1 aktarma, yürü → Marmaray = 0.
        public int TransferCount
        {
            get
            {
                int count = 0;
                string? lastLine = null;   // en son binilen aracın hattı
                foreach (var s in Steps)
                {
                    if (s.Line == "")
                        continue;          // yürüme
                    if (lastLine != null && s.Line != lastLine)
                        count++;
                    lastLine = s.Line;
                }
                return count;
            }
        }

        public int VehicleTypeCount => Steps.Select(s => s.Vehicle).Distinct().Count();
        public int WalkingMinutes => Connection.Minutes(Steps.Where(s => s.Vehicle == "Yürüme").Sum(s => s.DurationSec));
        public int FerryMinutes => Connection.Minutes(Steps.Where(s => s.Vehicle == "Vapur").Sum(s => s.DurationSec));

        // Yolun yüzde kaçı raylı sistemle (trafikten etkilenmeden) geçiyor
        public int RailPercent =>
            TotalSeconds == 0 ? 0 : 100 * Steps.Where(s => IsRail(s.Vehicle)).Sum(s => s.DurationSec) / TotalSeconds;

        // Aynı rotayı iki strateji bulursa birini elemek için
        public string Signature => string.Join(";", Steps.Select(s => $"{s.From}>{s.To}>{s.Line}"));

        public static bool IsRail(string vehicle) => RailVehicles.Contains(vehicle);

        // Trafiğe takılan araçlar (metrobüsün kendi yolu var, trafikten etkilenmez)
        public static bool IsRoad(string vehicle) => RoadVehicles.Contains(vehicle);

        // Art arda aynı hatla gidilen adımları tek parçada birleştirir (ekranda göstermek için)
        public List<RouteLeg> GetLegs()
        {
            var legs = new List<RouteLeg>();
            foreach (var s in Steps)
            {
                var last = legs.Count > 0 ? legs[^1] : null;
                if (last != null && last.Line == s.Line && last.Vehicle == s.Vehicle)
                {
                    last.To = s.To;
                    last.StopCount++;
                    last.Seconds += s.DurationSec;
                }
                else
                {
                    legs.Add(new RouteLeg
                    {
                        Vehicle = s.Vehicle,
                        Line = s.Line,
                        From = s.From,
                        To = s.To,
                        StopCount = 1,
                        Seconds = s.DurationSec
                    });
                }
            }
            return legs;
        }
    }
}
