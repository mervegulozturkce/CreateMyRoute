// ============================================================
// DepartureBoard.cs — bir aramada "durağa gelen ilk araç" sorusunu cevaplar (IDepartures)
// İçindekiler:
//   - DepartureBoard: bugünün tarifeleri (otobüs, vapur) + dünün tarifeleri (gece yarısını geçen seferler)
//   - Board: bağlantıya verilen saatte binince bekleme
//   - ClockOf: bir anın gece yarısından itibaren saniyesi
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

        public static readonly DepartureBoard Empty = new();

        private readonly List<(Timetable Table, int Offset)> _tables = new();

        // Bağlantı → saat listeleri (tablo kaydırmasıyla); boş dizi: saati bilinmiyor.
        // RoutePlanner stratejileri aynı anda çalışır: eşzamanlı sözlük
        private readonly ConcurrentDictionary<Connection, (List<int> Times, int Offset)[]> _known =
            new(ReferenceEqualityComparer.Instance);

        // Sefer saati olmayan, yalnızca bekleme aralığı bilinen hatlar (hat → en az / en çok dakika)
        private readonly IReadOnlyDictionary<string, (int Min, int Max)> _ranges;

        // today: bugünün tarife gününün tabloları; yesterday: dünün tarife gününün tabloları;
        // ranges: saati olmayan hatlarda bekleme aralığı (dakika; ortası beklenir)
        public DepartureBoard(IEnumerable<Timetable?>? today = null, IEnumerable<Timetable?>? yesterday = null,
                              IReadOnlyDictionary<string, (int Min, int Max)>? ranges = null)
        {
            _ranges = ranges ?? new Dictionary<string, (int, int)>();
            foreach (var t in today ?? Enumerable.Empty<Timetable?>())
                if (t != null)
                    _tables.Add((t, 0));
            foreach (var t in yesterday ?? Enumerable.Empty<Timetable?>())
                if (t != null)
                    _tables.Add((t, Day));
        }

        public Boarding Board(Connection c, int clock)
        {
            var lists = _known.GetOrAdd(c, Lookup);
            if (lists.Length == 0)
                return _ranges.TryGetValue(c.Line, out var r)
                    ? new Boarding(BoardingKind.Range, (r.Min + r.Max) * 30, 0, r.Min * 60, r.Max * 60)
                    : Boarding.Unknown;

            int? best = null;
            foreach (var (times, offset) in lists)
            {
                int i = Searching.LowerBound(times, clock + offset);
                if (i < times.Count && (best == null || times[i] - offset < best))
                    best = times[i] - offset;
            }
            return best is int next ? new Boarding(BoardingKind.Timed, next - clock, next) : Boarding.NoService;
        }

        public static int ClockOf(DateTime time) => (int)time.TimeOfDay.TotalSeconds;

        private (List<int> Times, int Offset)[] Lookup(Connection c) =>
            _tables.Select(t => (Times: t.Table.Times(c.Line, c.From, c.To), t.Offset))
                   .Where(t => t.Times != null)
                   .Select(t => (t.Times!, t.Offset))
                   .ToArray();
    }
}
