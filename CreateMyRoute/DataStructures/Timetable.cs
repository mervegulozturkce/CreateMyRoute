// ============================================================
// Timetable.cs — hatların duraktan geçiş saatleri (resmî sefer saatlerinden)
// İçindekiler:
//   - Add: bir aracın (hat, durak → sonraki durak) bağlantısına bindirdiği saat
//   - Next: verilen saatten sonra o bağlantıdan geçen ilk araç (ikili arama, O(log n))
//   - HasLine: bu hattın saatleri biliniyor mu
// ============================================================
// Saatler seferin tarife gününün gece yarısından itibaren saniye. Gece yarısını geçen seferlerde 86400'den büyük
// olabilir (GTFS "25:10:00" yazar): dünün tablosunda bugünün 01:10'u 86400 + 4200'dür.
// Anahtar yönlü: (hat, durak, sonraki durak). Aynı adlı durakta hattın iki yönü de durur (yolun iki yakası tek durak),
// yönü ayırmazsak karşı yöne giden araç da "gelen ilk araç" sayılırdı.
using CreateMyRoute.Algorithms;

namespace CreateMyRoute.DataStructures
{
    public class Timetable
    {
        private readonly Dictionary<(string Line, string From, string To), List<int>> _times = new();
        // Bağlantının kendi saati yoksa (ör. hattın dönüş yönü bu iki durağı başka sırayla geçiyor) hattın o duraktan
        // bütün geçişleri kullanılır
        private readonly Dictionary<(string Line, string Stop), List<int>> _byStop = new();
        private readonly HashSet<string> _lines = new();
        private volatile bool _sorted = true;

        // Toplam geçiş sayısı (log için)
        public int Count { get; private set; }

        public void Add(string line, string from, string to, int seconds)
        {
            Append(_times, (line, from, to), seconds);
            Append(_byStop, (line, from), seconds);
            _lines.Add(line);
            _sorted = false;
            Count++;
        }

        public bool HasLine(string line) => _lines.Contains(line);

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

        // Bağlantının ya da durağın saati var mı (yoksa bekleme bilinmez)
        public bool Knows(string line, string from, string to) =>
            _times.ContainsKey((line, from, to)) || _byStop.ContainsKey((line, from));

        private static void Append<TKey>(Dictionary<TKey, List<int>> map, TKey key, int seconds) where TKey : notnull
        {
            if (!map.TryGetValue(key, out var list))
                map[key] = list = new List<int>();
            list.Add(seconds);
        }

        // Saatler eklenirken sırasız gelir; ilk aramadan önce bir kez sıralanır (aynı anda birden çok arama olabilir)
        private void Sort()
        {
            if (_sorted)
                return;
            lock (_times)
            {
                if (_sorted)
                    return;
                foreach (var list in _times.Values.Concat(_byStop.Values))
                    list.Sort();
                _sorted = true;
            }
        }
    }
}
