// ============================================================
// Bfs.cs — BFS: kuyrukla katman katman arama (MyQueue kullanır)
// İçindekiler:
//   - FindFewestStops: en az duraklı rota (klasik BFS)
//   - FindFewestTransfers: en az aktarmalı rota (0-1 BFS: aynı hatla devam bu tur, aktarma sonraki tur)
//   - Key: (durak, hat) durumunun anahtarı
// ============================================================
//en az durakla giden rotayı bulan algoritma. burası çok işe yarıyor:)
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    public static class Bfs
    {
        // En az durak geçerek gidilen rota. Zaman: O(V + E), bellek: O(V)
        public static RouteResult? FindFewestStops(Graph graph, string from, string to)
        {
            if (!graph.HasStop(from) || !graph.HasStop(to))
                return null;
            if (from == to)
                return new RouteResult();

            var visited = new HashSet<string> { from };
            var cameBy = new Dictionary<string, Connection>();   // durak → oraya hangi bağlantıyla gelindi
            var queue = new MyQueue<string>();
            queue.Enqueue(from);

            while (!queue.IsEmpty)
            {
                string current = queue.Dequeue();
                if (current == to)
                    break;   // varışa ulaşıldı

                foreach (var c in graph.GetNeighbors(current))
                {
                    if (visited.Contains(c.To))
                        continue;   // bu durağa daha önce daha kısa yoldan gelindi

                    visited.Add(c.To);
                    cameBy[c.To] = c;
                    queue.Enqueue(c.To);
                }
            }

            if (!cameBy.ContainsKey(to))
                return null;   // varışa giden yol yok

            return PathBuilder.Build(cameBy, from, to);
        }

        // En az aktarmalı rota: 0-1 BFS.
        // Aynı hatta devam etmek ya da yürümek aktarma değildir (maliyet 0); başka hatta binmek 1 aktarmadır (maliyet 1).
        // İki kuyruk: "bu tur" k aktarmayla varılan durumları, "sonraki tur" k+1 aktarmayla varılanları tutar.
        // Bir tur bitmeden sonrakine geçilmez; böylece bir duruma ilk varış her zaman en az aktarmayla olur.
        // Durum = (durak, hat), Dijkstra'daki gibi. Zaman: O(E), bellek: O(E)
        public static RouteResult? FindFewestTransfers(Graph graph, string from, string to)
        {
            if (!graph.HasStop(from) || !graph.HasStop(to))
                return null;
            if (from == to)
                return new RouteResult();

            string startKey = Key(from, "");   // başlangıçta henüz hiçbir hatta değiliz
            var done = new HashSet<string>();
            var cameBy = new Dictionary<string, (Connection Conn, string PrevKey)>();
            var current = new MyQueue<(string Stop, string Line, Connection? Conn, string PrevKey)>();
            var next = new MyQueue<(string Stop, string Line, Connection? Conn, string PrevKey)>();
            current.Enqueue((from, "", null, ""));

            while (!current.IsEmpty)
            {
                while (!current.IsEmpty)   // bu turdaki (aynı aktarma sayılı) bütün durumlar
                {
                    var (stop, line, conn, prevKey) = current.Dequeue();
                    string key = Key(stop, line);
                    if (!done.Add(key))
                        continue;   // bu duruma daha önce daha az (ya da eşit) aktarmayla varıldı
                    if (conn != null)
                        cameBy[key] = (conn, prevKey);

                    if (stop == to)
                        return PathBuilder.Build(cameBy, startKey, key);

                    foreach (var c in graph.GetNeighbors(stop))
                    {
                        bool isWalk = c.Line == "";
                        string nextLine = isWalk ? line : c.Line;
                        bool isTransfer = !isWalk && line != "" && c.Line != line;

                        if (isTransfer)
                            next.Enqueue((c.To, nextLine, c, key));      // bir aktarma daha: sonraki tura
                        else
                            current.Enqueue((c.To, nextLine, c, key));   // aynı hat ya da yürüme: bu tura
                    }
                }

                (current, next) = (next, current);   // tur bitti, bir sonraki aktarma sayısına geç
            }

            return null;   // varışa giden yol yok
        }

        private static string Key(string stop, string line) => $"{stop}|{line}";
    }
}
