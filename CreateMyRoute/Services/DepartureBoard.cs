// ============================================================
// DepartureBoard.cs — bir aramada "durağa gelen ilk araç" sorusunu cevaplar (IDepartures)
// İçindekiler:
//   - DepartureBoard: bugünün tarifeleri (otobüs, vapur) + dünün tarifeleri (gece yarısını geçen seferler)
//   - Board: bağlantıya verilen saatte binince bekleme ve binilen seferin bağlantıdaki süresi
//   - Ride: aynı araçta kalınca seferin bağlantıdaki süresi; MinRide: bağlantının en kısa sefer süresi (A*)
//   - UnknownWaitMinutes: sefer saati bilinmeyen binişe eklenen tahmini bekleme
//   - windows: saati olmayan hatta (Marmaray) bağlantıya binilebilen saat aralığı; ilk trenden önce ona kadar beklenir,
//     son trenden sonra binilmez
//   - NightFrom / NightUntil / IsNight: dolmuş ve minibüse binilmeyen gece saatleri (23:00–06:00)
//   - ClockOf: bir anın gece yarısından itibaren saniyesi
//   - StationWalk: aktarma istasyonunda hatların peronları arası yürüme (stationWalks; OpenRouteService)
//   - TrafficAt / MinTraffic: karayolu süresine saat saat trafik katsayısı (roadTraffic; yola çıkılan saatte 1)
// ============================================================
// Saatler bugünün gece yarısından itibaren saniye. Dünün tablosunda gece yarısını geçen sefer 86400'den büyük
// yazılı (dün 25:10 = bugün 01:10), bu yüzden dünün tablosuna saat + 86400 ile bakılır.
// Bir arama aynı bağlantıyı defalarca sorar (her farklı hattan gelişte). Bağlantının saat listeleri ilk soruşta
// bulunur, sonra bağlantı nesnesiyle hatırlanır: hat / durak adlarından anahtar her seferinde yeniden hesaplanmaz.
using System.Collections.Concurrent;
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    public class DepartureBoard : IDepartures
    {
        public const int Day = 24 * 3600;

        // Kullanıcının kararı (Aralık 2026): sefer saati / sıklığı yayımlanmayan hatlarda (dolmuş, minibüs)
        // her binişe 10 dk tahmini bekleme eklenir (resmî değil; ekranda "tahmini" yazar). Eskiden 0 sayılıyordu: süre
        // iyimser çıkıyor, arama bu araçları "beklemesiz" sanıp gereksiz aktarma öneriyordu.
        public const int UnknownWaitMinutes = 10;

        // Kullanıcının kararı (Aralık 2026): dolmuş / minibüsün çalışma saati yayımlanmıyor; 23:00–06:00 arası bu
        // araçlara binilmez (Google Haritalar gece D31'i ancak 05:41'de öneriyordu). Binmiş olan araçta devam edebilir.
        public const int NightFrom = 23 * 3600, NightUntil = 6 * 3600;
        public static readonly DepartureBoard Empty = new();

        private readonly List<(Timetable Table, int Offset)> _tables = new();

        // Bağlantı → saat listeleri (tablo kaydırmasıyla); boş dizi: saati bilinmiyor.
        // RoutePlanner stratejileri aynı anda çalışır: eşzamanlı sözlük
        private readonly ConcurrentDictionary<Connection, (List<int> Times, List<int>? Rides, int Offset)[]> _known =
            new(ReferenceEqualityComparer.Instance);
        private readonly ConcurrentDictionary<Connection, int> _minRide = new(ReferenceEqualityComparer.Instance);

        // Sefer saati olmayan, yalnızca bekleme aralığı bilinen hatlar (hat → en az / en çok dakika)
        private readonly IReadOnlyDictionary<string, (int Min, int Max)> _ranges;

        // Bağlantıya (From, To) binilebilen saat aralığı (gece yarısından saniye; Last gece yarısını geçebilir)
        private readonly IReadOnlyDictionary<(string From, string To), (int First, int Last)> _windows;

        // Bugünün gece yarısından itibaren saat → karayolu süresine katsayı (null: saatlik trafik yok, hep 1)
        private readonly IReadOnlyList<double>? _roadTraffic;

        // (durak, gelinen hat, binilecek hat) → istasyon içi yürüme (saniye)
        private readonly IReadOnlyDictionary<(string Stop, string FromLine, string ToLine), int> _stationWalks;

        // today: bugünün tarife gününün tabloları; yesterday: dünün tarife gününün tabloları;
        // ranges: saati olmayan hatlarda bekleme aralığı (dakika; ortası beklenir)
        // windows: saati olmayan hatta bağlantıya binilebilen saat aralığı (StatedTripTimes.ServiceWindows)
        // roadTraffic: bugünün gece yarısından itibaren her saat için karayolu süresine katsayı (0: 00:00–01:00, 24: yarın
        //   00:00–01:00; son elemandan sonrası son eleman). Graf yola çıkış saatinin trafiğiyle kurulduğu için o saatte 1
        public DepartureBoard(IEnumerable<Timetable?>? today = null, IEnumerable<Timetable?>? yesterday = null,
                              IReadOnlyDictionary<string, (int Min, int Max)>? ranges = null,
                              IReadOnlyDictionary<(string From, string To), (int First, int Last)>? windows = null,
                              IReadOnlyList<double>? roadTraffic = null,
                              IReadOnlyDictionary<(string Stop, string FromLine, string ToLine), int>? stationWalks = null)
        {
            _stationWalks = stationWalks ?? new Dictionary<(string, string, string), int>();
            _ranges = ranges ?? new Dictionary<string, (int, int)>();
            _windows = windows ?? new Dictionary<(string, string), (int, int)>();
            _roadTraffic = roadTraffic is { Count: > 0 } ? roadTraffic : null;
            MinTraffic = _roadTraffic?.Min() ?? 1;
            foreach (var t in today ?? Enumerable.Empty<Timetable?>())
                if (t != null)
                    _tables.Add((t, 0));
            foreach (var t in yesterday ?? Enumerable.Empty<Timetable?>())
                if (t != null)
                    _tables.Add((t, Day));
        }

        public Boarding Board(Connection c, int clock)
        {
            if (MinibusNetworkBuilder.Vehicles.Contains(c.Vehicle) && IsNight(clock))
                return Boarding.NoService;
            var lists = _known.GetOrAdd(c, Lookup);
            if (lists.Length == 0)
            {
                if (!_ranges.TryGetValue(c.Line, out var r))
                    return new Boarding(BoardingKind.Unknown, UnknownWaitMinutes * 60);
                if (_windows.TryGetValue((c.From, c.To), out var w))
                {
                    int day = clock - ((clock % Day) + Day) % Day;   // clock'un günü (24 saati geçmişse ertesi gün)
                    int now = clock - day;
                    bool running = (now >= w.First && now <= w.Last) || now + Day <= w.Last;
                    if (!running && now < w.First)
                        return new Boarding(BoardingKind.Range, w.First - now, day + w.First, w.First - now, w.First - now);   // ilk tren
                    if (!running)
                        return Boarding.NoService;   // son tren geçti
                }
                return new Boarding(BoardingKind.Range, (r.Min + r.Max) * 30, 0, r.Min * 60, r.Max * 60);
            }

            int? best = null;
            int ride = 0;
            foreach (var (times, rides, offset) in lists)
            {
                int i = Searching.LowerBound(times, clock + offset);
                if (i < times.Count && (best == null || times[i] - offset < best))
                {
                    best = times[i] - offset;
                    ride = rides?[i] ?? 0;
                }
            }
            return best is int next ? new Boarding(BoardingKind.Timed, next - clock, next, RideSec: ride) : Boarding.NoService;
        }

        public int Ride(Connection c, int clock)
        {
            int? best = null;
            int ride = 0;
            foreach (var (times, rides, offset) in _known.GetOrAdd(c, Lookup))
            {
                if (rides == null)
                    continue;
                int i = Searching.LowerBound(times, clock + offset + 1) - 1;   // clock'ta ya da önce giren son sefer
                if (i >= 0 && (best == null || times[i] - offset > best))
                {
                    best = times[i] - offset;
                    ride = rides[i];
                }
            }
            return ride;
        }

        public double MinTraffic { get; }

        public int StationWalk(string stop, string fromLine, string toLine) =>
            _stationWalks.GetValueOrDefault((stop, fromLine, toLine));

        public double TrafficAt(Connection c, int clock)
        {
            if (_roadTraffic == null || !RouteResult.IsRoad(c.Vehicle))
                return 1;
            int hour = Math.Clamp(clock / 3600, 0, _roadTraffic.Count - 1);
            return _roadTraffic[hour];
        }

        public int MinRide(Connection c) =>
            _minRide.GetOrAdd(c, k => _known.GetOrAdd(k, Lookup)
                .SelectMany(l => l.Rides ?? new List<int>()).Where(r => r > 0).DefaultIfEmpty(0).Min());

        public static int ClockOf(DateTime time) => (int)time.TimeOfDay.TotalSeconds;

        // Saat (gece yarısından saniye, 24 saati geçebilir) 23:00–06:00 arasında mı
        public static bool IsNight(int clock)
        {
            int c = ((clock % Day) + Day) % Day;
            return c >= NightFrom || c < NightUntil;
        }

        private (List<int> Times, List<int>? Rides, int Offset)[] Lookup(Connection c) =>
            _tables.Select(t => (Times: t.Table.Times(c.Line, c.From, c.To), Rides: t.Table.Rides(c.Line, c.From, c.To), t.Offset))
                   .Where(t => t.Times != null)
                   .Select(t => (t.Times!, t.Rides, t.Offset))
                   .ToArray();
    }
}
