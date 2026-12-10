// ============================================================
// RouteResult.cs — bulunan bir rota ve ekranda gösterilen bilgileri
// İçindekiler:
//   - Steps: rotanın bağlantıları; süre, aktarma, durak, yürüme, vapur, raylı yüzde hesapları
//   - IsRail / IsRoad: raylı sistem mi, trafiğe takılan araç mı
//   - Schedule: her binişte durakta beklenen süre (sefer saatlerinden)
//   - Boards: bir bağlantıda araca binilir mi
//   - GetLegs: rotayı hat hat parçalara böler
//   - Signature: aynı rotayı iki kez göstermemek için imza
// ============================================================
//bulunan bir rotanın kendisi. Algoritma bir yol bulunca sonucu bu sınıfa koyar; sayfa da ekranda gösterdiği her şeyi buradan alır.

namespace CreateMyRoute.Models
{
    // Bulunan bir rota: sırayla binilen bağlantılar
    public class RouteResult
    {
        private static readonly HashSet<string> RailVehicles = new() { "Metro", "Marmaray", "Tramvay", "Füniküler", "Teleferik" };
        private static readonly HashSet<string> RoadVehicles = new() { "Otobüs", "Minibüs", "Dolmuş" };

        public List<Connection> Steps { get; } = new();

        // Adım sırası → o adımda araca binerken durakta bekleme (Schedule doldurur; boşsa bekleme hesaplanmamış)
        public Dictionary<int, Boarding> Boardings { get; } = new();

        // Rotayı hangi strateji buldu ("En hızlı", "Sadece raylı sistem"...)
        public string Label { get; set; } = "";

        public int StopCount => Steps.Count;

        // Sadece araçta / yolda geçen süre
        public int TotalSeconds => Steps.Sum(s => s.DurationSec);
        public int TotalMinutes => Connection.Minutes(TotalSeconds);

        // Duraklarda araç beklenen süre (sefer saati bilinen binişler)
        public int WaitSeconds => Boardings.Values.Sum(b => b.WaitSec);
        public int WaitMinutes => Connection.Minutes(WaitSeconds);

        // Beklemesi bilinmeyen binişler (sefer saati yayımlanmayan hatlar: metro, Marmaray, tramvay, minibüs...)
        public int UnknownWaits => Boardings.Values.Count(b => b.Kind == BoardingKind.Unknown);

        // Yol + bekleme: gerçeğe yakın toplam (Dijkstra'nın en küçüklediği değer)
        public int EstimatedSeconds => TotalSeconds + WaitSeconds;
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

        // Bu bağlantıda araca binilir mi: ilk araç, yürüdükten sonraki araç ya da başka hattın aracı
        // (aynı hatta devam eden araçta kalır). line: en son binilen hat, walked: bu durağa yürüyerek mi gelindi.
        // Dijkstra da aynı kuralla bekletir.
        public static bool Boards(Connection c, string line, bool walked) =>
            c.Line != "" && (walked || line == "" || c.Line != line);

        // Her binişte durağa varış saatinden sonra gelen ilk aracı bekler (startClock: yola çıkış saati, gece yarısından saniye).
        // Rotadaki bir hattın o saatten sonra seferi kalmamışsa false (rota bu saatte kullanılamaz).
        // Dijkstra'nın bulduğu rota da burada yeniden hesaplanır: tercih cezası / cost'la bulunan rotanın süresi gerçek süre olsun.
        public bool Schedule(IDepartures departures, int startClock)
        {
            Boardings.Clear();
            int time = 0;
            string line = "";
            bool walked = false;
            for (int i = 0; i < Steps.Count; i++)
            {
                var s = Steps[i];
                if (Boards(s, line, walked))
                {
                    var boarding = departures.Board(s, startClock + time);
                    if (boarding.Kind == BoardingKind.NoService)
                        return false;
                    Boardings[i] = boarding;
                    time += boarding.WaitSec;
                }
                time += s.DurationSec;
                walked = s.Line == "";
                if (!walked)
                    line = s.Line;
            }
            return true;
        }

        // Art arda aynı hatla gidilen adımları tek parçada birleştirir (ekranda göstermek için)
        public List<RouteLeg> GetLegs()
        {
            var legs = new List<RouteLeg>();
            for (int i = 0; i < Steps.Count; i++)
            {
                var s = Steps[i];
                var last = legs.Count > 0 ? legs[^1] : null;
                if (last != null && last.Line == s.Line && last.Vehicle == s.Vehicle && !Boardings.ContainsKey(i))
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
                        Seconds = s.DurationSec,
                        Boarding = Boardings.TryGetValue(i, out var b) ? b : null
                    });
                }
            }
            return legs;
        }
    }
}
