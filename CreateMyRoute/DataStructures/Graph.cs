// ============================================================
// Graph.cs — durak ve bağlantılardan oluşan graf (komşuluk listesi)
// İçindekiler:
//   - Kurma: AddStop, AddConnection (her bağlantı iki yönlü eklenir)
//   - Okuma: HasStop, GetNeighbors, GetLines
//   - Kapanışlar (dinamik kenar kaldırma): WithClosures, RemoveLine, CloseStop
//   - Canlı trafik: WithTraffic (otobüs / minibüs / dolmuş sürelerini uzatır)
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
                DurationMin = c.DurationMin
            });
            ConnectionCount++;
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

        // Trafik uygulanmış graf: otobüs, minibüs ve dolmuş süreleri factor ile çarpılır (factor 1,4 → 20 dk 28 dk olur).
        // Bağlantı nesneleri ortak grafla paylaşıldığı için değiştirilmez, karayolu bağlantıları için yenisi oluşturulur.
        // Zaman: O(V + E)
        public Graph WithTraffic(double factor)
        {
            if (factor <= 1)
                return this;   // trafik akıcı ya da bilinmiyor: süreler olduğu gibi

            var copy = new Graph();
            foreach (var (stop, list) in _adjacency)
                copy._adjacency[stop] = list.Select(c => RouteResult.IsRoad(c.Vehicle)
                    ? new Connection
                    {
                        From = c.From,
                        To = c.To,
                        Vehicle = c.Vehicle,
                        Line = c.Line,
                        DurationMin = (int)Math.Round(c.DurationMin * factor)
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
                            DurationMin = ends[i].DurationMin + ends[j].DurationMin
                        });
                    }
            }
        }
    }
}