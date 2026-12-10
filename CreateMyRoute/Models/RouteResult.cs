// ============================================================
// RouteResult.cs — bulunan bir rota ve ekranda gösterilen bilgileri
// İçindekiler:
//   - Steps: rotanın bağlantıları; süre, aktarma, durak, yürüme, vapur, raylı yüzde hesapları
//   - IsRail / IsRoad: raylı sistem mi, trafiğe takılan araç mı
//   - Schedule: her binişte durakta beklenen süre ve binilen seferin kendi süresi (sefer saatlerinden)
//   - StepSeconds / StepStart: adımın süresi ve yola çıkıştan kaç saniye sonra başladığı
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

        // Adım sırası → binilen seferin bu adımdaki süresi (Schedule doldurur; yoksa bağlantının ortalama süresi)
        private readonly Dictionary<int, int> _seconds = new();
        // Adımın yola çıkıştan kaç saniye sonra başladığı (bekleme sonrası; Schedule doldurur)
        private readonly List<int> _starts = new();

        // Rotayı hangi strateji buldu ("En hızlı", "Sadece raylı sistem"...)
        public string Label { get; set; } = "";

        public int StopCount => Steps.Count;

        // Sadece araçta / yolda geçen süre
        public int TotalSeconds => Enumerable.Range(0, Steps.Count).Sum(StepSeconds);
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
            TotalSeconds == 0 ? 0 : 100 * Enumerable.Range(0, Steps.Count).Where(i => IsRail(Steps[i].Vehicle)).Sum(StepSeconds) / TotalSeconds;

        // Adımın süresi: Schedule binilen seferin süresini bulduysa o, yoksa bağlantının ortalama süresi
        public int StepSeconds(int i) => _seconds.TryGetValue(i, out int s) ? s : Steps[i].DurationSec;

        // Adımın yola çıkıştan kaç saniye sonra başladığı; Schedule çalışmadıysa null
        public int? StepStart(int i) => i < _starts.Count ? _starts[i] : null;

        // Aynı rotayı iki strateji bulursa birini elemek için
        public string Signature => string.Join(";", Steps.Select(s => $"{s.From}>{s.To}>{s.Line}"));

        public static bool IsRail(string vehicle) => RailVehicles.Contains(vehicle);

        // Trafiğe takılan araçlar (metrobüsün kendi yolu var, trafikten etkilenmez)
        public static bool IsRoad(string vehicle) => RoadVehicles.Contains(vehicle);

        // Bu bağlantıda araca binilir mi: ilk araç, yürüdükten sonraki araç, başka hattın aracı ya da aynı hatta ters
        // yöne dönüş (inip karşı perondaki aracı beklemek; previous: bu durağa gelinen bağlantı). Aynı hatta aynı yöne
        // devam eden araçta kalır. line: en son binilen hat, walked: bu durağa yürüyerek mi gelindi.
        // Dijkstra da aynı kuralla bekletir.
        public static bool Boards(Connection c, string line, bool walked, Connection? previous = null) =>
            c.Line != "" && (walked || line == "" || c.Line != line || (previous != null && previous.Line == c.Line && previous.From == c.To));

        // Her binişte durağa varış saatinden sonra gelen ilk aracı bekler (startClock: yola çıkış saati, gece yarısından saniye).
        // Rotadaki bir hattın o saatten sonra seferi kalmamışsa false (rota bu saatte kullanılamaz).
        // Dijkstra'nın bulduğu rota da burada yeniden hesaplanır: tercih cezası / cost'la bulunan rotanın süresi gerçek süre olsun.
        public bool Schedule(IDepartures departures, int startClock)
        {
            Boardings.Clear();
            _seconds.Clear();
            _starts.Clear();
            int time = 0;
            string line = "";
            bool walked = false;
            for (int i = 0; i < Steps.Count; i++)
            {
                var s = Steps[i];
                if (Boards(s, line, walked, i > 0 ? Steps[i - 1] : null))
                {
                    var boarding = departures.Board(s, startClock + time, transfer: line != "");
                    if (boarding.Kind == BoardingKind.NoService)
                        return false;
                    Boardings[i] = boarding;
                    time += boarding.WaitSec;
                    if (boarding.RideSec > 0)
                        _seconds[i] = s.SecondsFor(boarding.RideSec);
                }
                else if (s.Line != "" && departures.Ride(s, startClock + time) is int ride and > 0)
                    _seconds[i] = s.SecondsFor(ride);   // aynı araçta devam: seferin süresi
                _starts.Add(time);
                time += StepSeconds(i);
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
                    last.Seconds += StepSeconds(i);
                    last.Estimated |= s.Estimated;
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
                        Seconds = StepSeconds(i),
                        StartSec = StepStart(i),
                        Estimated = s.Estimated,
                        Boarding = Boardings.TryGetValue(i, out var b) ? b : null
                    });
                }
            }
            return legs;
        }
    }
}
