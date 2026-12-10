// ============================================================
// Graph.cs — durak ve bağlantılardan oluşan graf (komşuluk listesi)
// İçindekiler:
//   - Kurma: AddStop, AddConnection (her bağlantı iki yönlü eklenir), AddDirected (tek yön: yürüme)
//   - Okuma: HasStop, GetNeighbors, GetLines, CountLineLinks
//   - Hat süresi: SetLineDuration (açıklanmış süreler, Marmaray)
//   - Kapanışlar (dinamik kenar kaldırma): WithClosures, RemoveLine, RemoveVehicle, CloseStop
//   - Hat parçası kapanışları (İETT): WithLineClosures, RemoveLineSegment, CloseLineAt, RemoveLink
//   - Tarife günü: WithoutLinks (bugün seferi olmayan otobüs bağlantıları tek geçişte çıkarılır)
//   - Canlı trafik: WithTraffic (karayolu sürelerini trafiğe göre uzatır / kısaltır)
//   - Clone: aramaya özel kopya (ortak graf bozulmasın)
// ============================================================
//graf kulandım
using CreateMyRoute.Models;

namespace CreateMyRoute.DataStructures
{
    // Yönsüz graf: her durak için o duraktan çıkan bağlantıların listesi (komşuluk listesi)
    public class Graph
    {
        private readonly Dictionary<string, List<Connection>> _adjacency = new();

        public int StopCount => _adjacency.Count;
        public int ConnectionCount { get; private set; }
        public IEnumerable<string> Stops => _adjacency.Keys;

        public void AddStop(string name)
        {
            if (!_adjacency.ContainsKey(name))
                _adjacency[name] = new List<Connection>();
        }

        // CSV'deki tek satır iki yönlü eklenir: A→B ve B→A
        public void AddConnection(Connection c)
        {
            if (!_adjacency.ContainsKey(c.From) || !_adjacency.ContainsKey(c.To))
                throw new ArgumentException($"Bilinmeyen durak: {c.From} - {c.To}");

            _adjacency[c.From].Add(c);
            _adjacency[c.To].Add(new Connection
            {
                From = c.To,
                To = c.From,
                Vehicle = c.Vehicle,
                Line = c.Line,
                DurationSec = c.DurationSec
            });
            ConnectionCount++;
        }

        // Tek yönlü bağlantı: yürüme süresi iki yönde farklı olabilir (ORS her yönü ayrı hesaplar).
        // Ters yönü zaten varsa iki yönlü bir bağlantı sayılır, sayaç artmaz.
        public void AddDirected(Connection c)
        {
            if (!_adjacency.ContainsKey(c.From) || !_adjacency.ContainsKey(c.To))
                throw new ArgumentException($"Bilinmeyen durak: {c.From} - {c.To}");

            if (!_adjacency[c.To].Any(back => back.To == c.From && back.Line == c.Line && back.Vehicle == c.Vehicle))
                ConnectionCount++;
            _adjacency[c.From].Add(c);
        }

        public bool HasStop(string name) => _adjacency.ContainsKey(name);

        public List<Connection> GetNeighbors(string stop) =>
            _adjacency.TryGetValue(stop, out var list) ? list : new List<Connection>();

        // Graftaki hatlar (araç türüyle); arayüzde "kapalı hat" seçimi için. O(E)
        public List<(string Vehicle, string Line)> GetLines() =>
            _adjacency.Values.SelectMany(list => list)
                .Where(c => c.Line != "")
                .Select(c => (c.Vehicle, c.Line))
                .Distinct()
                .ToList();

        // Kapanışlar uygulanmış graf. Kapanış yoksa grafın kendisi döner (kopyalamaya gerek yok).
        // Kopya alınır, çünkü bu graf bütün kullanıcıların ortak grafı: bir aramadaki kapanış diğerlerini etkilememeli.
        // Zaman: O(V + E) kopya + kapanışlar
        public Graph WithClosures(IEnumerable<string> closedLines, IEnumerable<string> closedStops)
        {
            if (!closedLines.Any() && !closedStops.Any())
                return this;

            var copy = Clone();
            foreach (var line in closedLines)
                copy.RemoveLine(line);
            foreach (var stop in closedStops)
                copy.CloseStop(stop);
            return copy;
        }

        // Hattın bağlantı sayısı (iki yönlü bağlantı bir kez sayılır). O(E)
        public int CountLineLinks(string line) =>
            _adjacency.Values.Sum(list => list.Count(c => c.Line == line)) / 2;

        // Hattın bütün bağlantılarına aynı süre verilir (iki yönde de). O(E)
        public void SetLineDuration(string line, int seconds)
        {
            foreach (var c in _adjacency.Values.SelectMany(list => list).Where(c => c.Line == line))
                c.DurationSec = seconds;
        }

        // Bağlantısı kalmamış durağı siler (eski veriden kalan, İETT'de olmayan durak). Bağlantısı varsa silinmez. O(1)
        public bool RemoveStop(string name) =>
            _adjacency.TryGetValue(name, out var list) && list.Count == 0 && _adjacency.Remove(name);

        // Hat parçası kapanışları uygulanmış graf (İETT duyuruları). Yoksa grafın kendisi döner.
        // segments: hat bu iki durak arasında çalışmıyor; lineStops: hat bu durağa uğramıyor.
        // Zaman: O(V + E) kopya + her kapanış için O(V + E)
        public Graph WithLineClosures(IEnumerable<(string Line, string From, string To)> segments,
                                      IEnumerable<(string Line, string Stop)> lineStops)
        {
            if (!segments.Any() && !lineStops.Any())
                return this;

            var copy = Clone();
            foreach (var (line, from, to) in segments)
                copy.RemoveLineSegment(line, from, to);
            foreach (var (line, stop) in lineStops)
                copy.CloseLineAt(line, stop);
            return copy;
        }

        // Verilen bağlantılar (hat, nereden, nereye) çıkarılmış graf: bugünün tarifesinde seferi olmayan otobüs bağlantıları.
        // Liste boşsa grafın kendisi döner. Tek geçişte süzülür (her bağlantı için ayrı RemoveLineSegment yerine).
        // Zaman: O(V + E), links HashSet olduğu için her bağlantıya O(1) bakılır
        public Graph WithoutLinks(IReadOnlySet<(string Line, string From, string To)> links)
        {
            if (links.Count == 0)
                return this;

            var copy = new Graph();
            int removed = 0;
            foreach (var (stop, list) in _adjacency)
            {
                var kept = list.Where(c => c.Line == "" || !links.Contains((c.Line, c.From, c.To))).ToList();
                removed += list.Count - kept.Count;
                copy._adjacency[stop] = kept;
            }
            copy.ConnectionCount = ConnectionCount - removed / 2;   // her bağlantı iki yönde saklanıyor
            return copy;
        }

        // Trafik uygulanmış graf: bütün karayolu araçlarının süreleri aynı katsayıyla çarpılır (1,4 → 20 dk 28 dk; 0,8 → 16 dk)
        public Graph WithTraffic(double factor) => WithTraffic(vehicle => RouteResult.IsRoad(vehicle) ? factor : 1);

        // Araç türüne göre katsayı (otobüs tarifesi ortalama trafiğe, minibüs süresi trafiksiz yola göre).
        // Bağlantı nesneleri ortak grafla paylaşıldığı için değiştirilmez, katsayısı 1 olmayanlar için yenisi oluşturulur.
        // Zaman: O(V + E)
        public Graph WithTraffic(Func<string, double> factorOf)
        {
            var factors = new Dictionary<string, double>();
            double Of(string vehicle) => factors.TryGetValue(vehicle, out var f) ? f : factors[vehicle] = factorOf(vehicle);
            if (_adjacency.Values.SelectMany(l => l).Select(c => c.Vehicle).Distinct().All(v => Of(v) == 1))
                return this;   // trafik ortalamada ya da bilinmiyor: süreler olduğu gibi

            var copy = new Graph();
            foreach (var (stop, list) in _adjacency)
                copy._adjacency[stop] = list.Select(c => Of(c.Vehicle) is var f && f != 1
                    ? new Connection
                    {
                        From = c.From,
                        To = c.To,
                        Vehicle = c.Vehicle,
                        Line = c.Line,
                        DurationSec = (int)Math.Round(c.DurationSec * f)
                    }
                    : c).ToList();
            copy.ConnectionCount = ConnectionCount;
            return copy;
        }

        // Grafın kopyası: her durağın bağlantı listesi yeni bir listeye kopyalanır. O(V + E)
        public Graph Clone()
        {
            var copy = new Graph();
            foreach (var (stop, list) in _adjacency)
                copy._adjacency[stop] = new List<Connection>(list);
            copy.ConnectionCount = ConnectionCount;
            return copy;
        }

        // Hat kapalı (hiç çalışmıyor): o hattın bütün bağlantıları silinir. O(V + E)
        public void RemoveLine(string line)
        {
            int removed = 0;
            foreach (var list in _adjacency.Values)
                removed += list.RemoveAll(c => c.Line == line);
            ConnectionCount -= removed / 2;   // her bağlantı iki yönde saklanıyor
        }

        // Bir araç türünün bütün bağlantıları silinir (elle yazılmış yürüme bağlantıları). O(V + E)
        public void RemoveVehicle(string vehicle)
        {
            var links = new HashSet<(string, string)>();
            foreach (var list in _adjacency.Values)
            {
                foreach (var c in list.Where(c => c.Vehicle == vehicle))
                    links.Add(string.CompareOrdinal(c.From, c.To) < 0 ? (c.From, c.To) : (c.To, c.From));
                list.RemoveAll(c => c.Vehicle == vehicle);
            }
            ConnectionCount -= links.Count;
        }

        // Hattın iki durak arasındaki parçası kapalı ("Zincirlikuyu – Söğütlüçeşme arasında hizmet veremeyecek").
        // Hattın kendi bağlantıları üzerinde BFS ile from'dan to'ya giden yol bulunur, yoldaki bağlantılar silinir.
        // Hattın geri kalanı çalışmaya devam eder. Yol yoksa (durak o hatta değil) hiçbir şey değişmez. O(V + E)
        public bool RemoveLineSegment(string line, string from, string to)
        {
            if (from == to || !HasStop(from) || !HasStop(to))
                return false;

            var previous = new Dictionary<string, string> { [from] = from };
            var queue = new Queue<string>();
            queue.Enqueue(from);
            while (queue.Count > 0 && !previous.ContainsKey(to))
            {
                string stop = queue.Dequeue();
                foreach (var c in _adjacency[stop])
                    if (c.Line == line && previous.TryAdd(c.To, stop))
                        queue.Enqueue(c.To);
            }
            if (!previous.ContainsKey(to))
                return false;

            for (string stop = to; stop != from; stop = previous[stop])
                RemoveLink(line, previous[stop], stop);
            return true;
        }

        // Hat bu durağa uğramıyor: hattın bu duraktaki bağlantıları silinir, diğer hatlar durmaya devam eder.
        // CloseStop'tan farkı: komşular birbirine bağlanmaz, çünkü otobüs başka yoldan gider ve o yolun süresi bilinmiyor
        // (tahmin edilmez). O(d), d = durağın bağlantı sayısı
        public void CloseLineAt(string line, string stop)
        {
            if (!_adjacency.TryGetValue(stop, out var list))
                return;
            foreach (var c in list.Where(c => c.Line == line).ToList())
                RemoveLink(line, stop, c.To);
        }

        // Durak kapalı: araçlar durmadan geçer. O(d²), d = durağın bağlantı sayısı
        // 1) Durağa giren ve çıkan araç bağlantıları silinir: orada binilemez, inilemez.
        // 2) Aynı hattın iki komşusu birbirine bağlanır: Şişhane → Osmanbey (M2), süreler toplanır.
        // 3) Yürüme bağlantıları kalır: istasyon kapalı ama oraya yürüyerek gidilebilir.
        public void CloseStop(string stop)
        {
            if (!_adjacency.TryGetValue(stop, out var list))
                return;

            var vehicleLinks = list.Where(c => c.Line != "").ToList();
            foreach (var c in vehicleLinks)
            {
                list.Remove(c);
                _adjacency[c.To].RemoveAll(back => back.To == stop && back.Line == c.Line);   // ters yön
                ConnectionCount--;
            }

            foreach (var sameLine in vehicleLinks.GroupBy(c => c.Line))
            {
                var ends = sameLine.ToList();
                for (int i = 0; i < ends.Count; i++)
                    for (int j = i + 1; j < ends.Count; j++)
                    {
                        if (ends[i].To == ends[j].To)
                            continue;
                        AddConnection(new Connection
                        {
                            From = ends[i].To,
                            To = ends[j].To,
                            Vehicle = ends[i].Vehicle,
                            Line = ends[i].Line,
                            DurationSec = ends[i].DurationSec + ends[j].DurationSec
                        });
                    }
            }
        }

        // a ile b arasındaki hat bağlantısını iki yönde de siler
        private void RemoveLink(string line, string a, string b)
        {
            int removed = _adjacency[a].RemoveAll(c => c.To == b && c.Line == line);
            _adjacency[b].RemoveAll(c => c.To == a && c.Line == line);
            ConnectionCount -= removed;
        }
    }
}