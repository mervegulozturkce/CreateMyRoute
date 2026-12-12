// ============================================================
// RouteResult.cs — bulunan bir rota ve ekranda gösterilen bilgileri
// İçindekiler:
//   - Steps: rotanın bağlantıları; süre, aktarma, durak, yürüme, vapur, raylı yüzde hesapları
//   - IsRail / IsRoad: raylı sistem mi, trafiğe takılan araç mı
//   - Schedule: her binişte durakta beklenen süre ve binilen seferin kendi süresi (sefer saatlerinden)
//   - FirstWaitSeconds: ilk durakta bekleme (yola o kadar geç çıkılabilir; ekranda "en geç şu saatte çık")
//   - StepSeconds / StepStart: adımın süresi ve yola çıkıştan kaç saniye sonra başladığı
//   - Boards: bir bağlantıda araca binilir mi
//   - Range: en iyi ve en kötü durumdaki süre (trafiğin o saatteki en sakin / en yoğun günü, sefer aralığı, Marmaray bekleme aralığı)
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

        // Aktarma istasyonlarında hatların peronları arası yürüme (bağlantı değil, binişin parçası)
        public int StationWalkSeconds => Boardings.Values.Sum(b => b.WalkSec);

        // Beklemesi bilinmeyen binişler (sefer saati yayımlanmayan hatlar: metro, Marmaray, tramvay, minibüs...)
        public int UnknownWaits => Boardings.Values.Count(b => b.Kind == BoardingKind.Unknown);

        // Yol + bekleme: gerçeğe yakın toplam (Dijkstra'nın en küçüklediği değer)
        public int EstimatedSeconds => TotalSeconds + WaitSeconds + StationWalkSeconds;

        // İlk binişte durakta beklenen süre: yola bu kadar geç çıkılırsa aynı araca beklemeden binilir (Google Haritalar'ın
        // gösterdiği gibi). Yalnızca aracın saati biliniyorsa (tarife / sefer sıklığı); tahmini 10 dk ya da Marmaray'ın
        // 8–15 dk beklemesinde 0. Schedule'dan sonra anlamlı.
        public int FirstWaitSeconds =>
            Boardings.Count > 0 && Boardings.MinBy(b => b.Key).Value is { Kind: BoardingKind.Timed } first ? first.WaitSec : 0;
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
        public int WalkingMinutes => Connection.Minutes(Steps.Where(s => s.Vehicle == "Yürüme").Sum(s => s.DurationSec) + StationWalkSeconds);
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
                int ride = 0;
                if (Boards(s, line, walked, i > 0 ? Steps[i - 1] : null))
                {
                    var boarding = departures.Transfer(s, startClock + time, line, walked);
                    if (boarding.Kind == BoardingKind.NoService)
                        return false;
                    Boardings[i] = boarding;
                    time += boarding.WalkSec + boarding.WaitSec;
                    ride = boarding.RideSec;
                }
                else if (s.Line != "")
                    ride = departures.Ride(s, startClock + time);   // aynı araçta devam: seferin süresi
                _seconds[i] = departures.Seconds(s, ride, startClock + time);   // o saatin trafiğiyle
                _starts.Add(time);
                time += StepSeconds(i);
                walked = s.Line == "";
                if (!walked)
                    line = s.Line;
            }
            return true;
        }

        // En iyi ve en kötü durumdaki toplam süre (saniye; Schedule'dan sonra). Ortadaki tahmin EstimatedSeconds; her parçanın
        // veriden bilinen oynama payı ayrı ayrı en iyi / en kötü hâliyle toplanır (hepsi aynı anda en kötü olursa: üst sınır):
        //   - karayolu adımı (otobüs, minibüs, dolmuş): süre × road(adım) katsayıları (trafiğin o saatteki en sakin / en yoğun günü)
        //   - sefer aralığı bilinen raylı hatta bekleme (headway: hat → saniye): sefer saatleri aralıktan türetildiği için
        //     trenin gerçek geçişi bilinmez; bekleme 0 ile aralık arası (aktarmada aktarma payı eklenir). İlk trene kadar
        //     beklemek gibi aralıktan uzun bekleme sabittir.
        //   - aralıklı bekleme (Marmaray 8–15 dk): aralığın ucu
        //   - otobüs / vapur tarifesi, yürüme, bilinmeyen bekleme (minibüs 10 dk): sabit (veride aralık yok)
        public (int Best, int Worst) Range(Func<int, (double Low, double High)> road, Func<string, int?> headway)
        {
            double best = 0, worst = 0;
            bool rode = false;   // daha önce araca binildi mi (aktarma payı)
            for (int i = 0; i < Steps.Count; i++)
            {
                var s = Steps[i];
                int seconds = StepSeconds(i);
                var (low, high) = IsRoad(s.Vehicle) ? road(i) : (1, 1);
                best += seconds * low;
                worst += seconds * high;

                if (Boardings.TryGetValue(i, out var b))
                {
                    var (waitLow, waitHigh) = WaitRange(b, IsRail(s.Vehicle) ? headway(s.Line) : null, rode);
                    best += b.WalkSec + waitLow;    // istasyon içi yürüme sabit
                    worst += b.WalkSec + waitHigh;
                }
                rode |= s.Line != "";
            }
            return ((int)Math.Round(best), (int)Math.Round(worst));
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

        // Bir binişte beklemenin en iyi / en kötü hâli (Range'in kuralları)
        private static (int Low, int High) WaitRange(Boarding b, int? headwaySec, bool transfer)
        {
            if (b.Kind == BoardingKind.Range)
                return (b.MinSec, b.MaxSec);
            int margin = transfer ? Math.Max(0, Boarding.TransferMarginSec - b.WalkSec) : 0;   // pay peron yürüyüşünü kapsar
            if (b.Kind == BoardingKind.Timed && headwaySec is int h and > 0 && b.WaitSec <= margin + h)
                return (margin, margin + h);
            return (b.WaitSec, b.WaitSec);
        }
    }
}
