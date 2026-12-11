// ============================================================
// Timetable.cs — hatların duraktan geçiş saatleri (resmî sefer saatlerinden)
// İçindekiler:
//   - Add: bir aracın (hat, durak → sonraki durak) bağlantısına girdiği saat ve o seferin bağlantıdaki süresi
//   - Next: verilen saatten sonra o bağlantıdan geçen ilk araç (ikili arama, O(log n))
//   - Times / Rides: bağlantının sıralı geçiş saatleri ve aynı sıradaki sefer süreleri
//   - MinRide: bağlantının en kısa sefer süresi (A* tahmini)
//   - AddRange: bir bağlantının birden çok geçişi tek seferde (açılışta İETT'nin milyonlarca geçişi)
//   - Prepare: saatleri şimdi sıralar (açılışta tablolar paralel hazırlansın, ilk arama beklemesin)
//   - HasLine: bu hattın saatleri biliniyor mu
// ============================================================
// Saatler seferin tarife gününün gece yarısından itibaren saniye. Gece yarısını geçen seferlerde 86400'den büyük
// olabilir (GTFS "25:10:00" yazar): dünün tablosunda bugünün 01:10'u 86400 + 4200'dür.
// Anahtar yönlü: (hat, durak, sonraki durak). Aynı adlı durakta hattın iki yönü de durur (yolun iki yakası tek durak),
// yönü ayırmazsak karşı yöne giden araç da "gelen ilk araç" sayılırdı.
// Sefer süresi (ride): o seferin bu bağlantıyı kaç saniyede geçtiği (İETT'de her seferin kendi süresinden; sabah ve
// akşam farklı). 0: bilinmiyor (bağlantının ortalama süresi kullanılır).
using CreateMyRoute.Algorithms;

namespace CreateMyRoute.DataStructures
{
    public class Timetable
    {
        // Eklenirken: (saat << 24) | süre; sıralanınca saat ve süre ayrı listelere ayrılır
        private readonly Dictionary<(string Line, string From, string To), List<long>> _raw = new();
        private readonly Dictionary<(string Line, string From, string To), List<int>> _times = new();
        private readonly Dictionary<(string Line, string From, string To), List<int>> _rides = new();
        private readonly Dictionary<(string Line, string From, string To), int> _minRide = new();
        // Bağlantının kendi saati yoksa (ör. hattın dönüş yönü bu iki durağı başka sırayla geçiyor) hattın o duraktan
        // bütün geçişleri kullanılır
        private readonly Dictionary<(string Line, string Stop), List<int>> _byStop = new();
        private readonly HashSet<string> _lines = new();
        private volatile bool _sorted = true;

        // Toplam geçiş sayısı (log için)
        public int Count { get; private set; }

        // ride: bu seferin bağlantıdaki süresi (saniye), 0 = bilinmiyor
        public void Add(string line, string from, string to, int seconds, int ride = 0) =>
            AddRange(line, from, to, new[] { (seconds, ride) });

        // Add'in toplu hâli: bağlantının listeleri bir kez aranır (her geçişte değil). passes: (saat, süre)
        public void AddRange(string line, string from, string to, IReadOnlyCollection<(int Seconds, int Ride)> passes)
        {
            if (passes.Count == 0)
                return;
            if (!_raw.TryGetValue((line, from, to), out var raw))
                _raw[(line, from, to)] = raw = new List<long>();
            if (!_byStop.TryGetValue((line, from), out var byStop))
                _byStop[(line, from)] = byStop = new List<int>();
            foreach (var (seconds, ride) in passes)
            {
                raw.Add(((long)seconds << 24) | (uint)Math.Clamp(ride, 0, (1 << 24) - 1));
                byStop.Add(seconds);
            }
            _lines.Add(line);
            _sorted = false;
            Count += passes.Count;
        }

        public bool HasLine(string line) => _lines.Contains(line);

        // Saatleri şimdi sıralar; yapılmazsa ilk soruda yapılır (sonuç aynı)
        public void Prepare() => Sort();

        // clock'tan (dahil) sonra bu bağlantıdan geçen ilk aracın saati; o saatten sonra araç yoksa null.
        // Bağlantının da durağın da saati yoksa null (HasLine ile ayırt edilir).
        public int? Next(string line, string from, string to, int clock)
        {
            Sort();
            var times = _times.GetValueOrDefault((line, from, to)) ?? _byStop.GetValueOrDefault((line, from));
            if (times == null)
                return null;
            int i = Searching.LowerBound(times, clock);
            return i < times.Count ? times[i] : null;
        }

        // Bağlantıdan geçiş saatleri, sıralı (bağlantının saati yoksa durağınki); hiçbiri yoksa null
        public List<int>? Times(string line, string from, string to)
        {
            if (!_lines.Contains(line))
                return null;
            Sort();
            return _times.GetValueOrDefault((line, from, to)) ?? _byStop.GetValueOrDefault((line, from));
        }

        // Times(line, from, to) ile aynı sıradaki sefer süreleri (0: bilinmiyor). Bağlantının kendi saati yoksa null:
        // durağın başka bağlantılara giden seferlerinin süresi bu bağlantıya ait değildir.
        public List<int>? Rides(string line, string from, string to)
        {
            if (!_lines.Contains(line))
                return null;
            Sort();
            return _rides.GetValueOrDefault((line, from, to));
        }

        // Bağlantının seferlerindeki en kısa süre (saniye); bilinmiyorsa 0
        public int MinRide(string line, string from, string to)
        {
            if (!_lines.Contains(line))
                return 0;
            Sort();
            return _minRide.GetValueOrDefault((line, from, to));
        }

        // Bağlantının ya da durağın saati var mı (yoksa bekleme bilinmez)
        public bool Knows(string line, string from, string to) =>
            _raw.ContainsKey((line, from, to)) || _byStop.ContainsKey((line, from));

        // Saatler eklenirken sırasız gelir; ilk aramadan önce bir kez sıralanır (aynı anda birden çok arama olabilir)
        private void Sort()
        {
            if (_sorted)
                return;
            lock (_raw)
            {
                if (_sorted)
                    return;
                foreach (var (key, raw) in _raw)
                {
                    raw.Sort();
                    _times[key] = raw.Select(x => (int)(x >> 24)).ToList();
                    _rides[key] = raw.Select(x => (int)(x & ((1 << 24) - 1))).ToList();
                    _minRide[key] = _rides[key].Where(r => r > 0).DefaultIfEmpty(0).Min();
                }
                foreach (var list in _byStop.Values)
                    list.Sort();
                _sorted = true;
            }
        }
    }
}
