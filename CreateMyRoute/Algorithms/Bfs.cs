// ============================================================
// Bfs.cs — BFS: kuyrukla katman katman arama (MyQueue kullanır)
// İçindekiler:
//   - FindFewestStops: en az duraklı rota (klasik BFS)
//   - FindFewestTransfers: en az aktarmalı rota (0-1 BFS: aynı hatla devam bu tur, aktarma sonraki tur)
//   - Key: (durak, hat, yürüyerek mi gelindi) durumunun anahtarı
// Art arda iki yürüme yok (kullanıcının kararı): yürüme en fazla 10 dk'lık tek parça, sonra bir araca binilir
// ============================================================
//en az durakla giden rotayı bulan algoritma. burası çok işe yarıyor:)
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    public static class Bfs
    {
        // En az durak geçerek gidilen rota. Durum = (durak, yürüyerek mi gelindi): yürüyerek gelinen yerden yeniden yürünmez.
        // Zaman: O(V + E), bellek: O(V)
        public static RouteResult? FindFewestStops(Graph graph, string from, string to)
        {
            if (!graph.HasStop(from) || !graph.HasStop(to))
                return null;
            if (from == to)
                return new RouteResult();

            var startKey = Key(from, "", false);
            var visited = new HashSet<SearchState> { startKey };
            var cameBy = new Dictionary<SearchState, (Connection Conn, SearchState PrevKey)>();   // durum → oraya hangi bağlantıyla gelindi
            var queue = new MyQueue<(string Stop, bool Walked)>();
            queue.Enqueue((from, false));

            while (!queue.IsEmpty)
            {
                var (current, walked) = queue.Dequeue();
                var key = Key(current, "", walked);
                if (current == to)
                    return PathBuilder.Build(cameBy, startKey, key);   // varışa ulaşıldı

                foreach (var c in graph.GetNeighbors(current))
                {
                    bool isWalk = c.Line == "";
                    if (isWalk && walked)
                        continue;   // art arda ikinci yürüme yok
                    var nextKey = Key(c.To, "", isWalk);
                    if (!visited.Add(nextKey))
                        continue;   // bu duruma daha önce daha kısa yoldan gelindi

                    cameBy[nextKey] = (c, key);
                    queue.Enqueue((c.To, isWalk));
                }
            }

            return null;   // varışa giden yol yok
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

            var startKey = Key(from, "", false);   // başlangıçta henüz hiçbir hatta değiliz
            var done = new HashSet<SearchState>();
            var cameBy = new Dictionary<SearchState, (Connection Conn, SearchState PrevKey)>();
            var current = new MyQueue<(string Stop, string Line, bool Walked, Connection? Conn, SearchState PrevKey)>();
            var next = new MyQueue<(string Stop, string Line, bool Walked, Connection? Conn, SearchState PrevKey)>();
            current.Enqueue((from, "", false, null, default));

            while (!current.IsEmpty)
            {
                while (!current.IsEmpty)   // bu turdaki (aynı aktarma sayılı) bütün durumlar
                {
                    var (stop, line, walked, conn, prevKey) = current.Dequeue();
                    var key = Key(stop, line, walked);
                    if (!done.Add(key))
                        continue;   // bu duruma daha önce daha az (ya da eşit) aktarmayla varıldı
                    if (conn != null)
                        cameBy[key] = (conn, prevKey);

                    if (stop == to)
                        return PathBuilder.Build(cameBy, startKey, key);

                    foreach (var c in graph.GetNeighbors(stop))
                    {
                        bool isWalk = c.Line == "";
                        if (isWalk && walked)
                            continue;   // art arda ikinci yürüme yok
                        string nextLine = isWalk ? line : c.Line;
                        bool isTransfer = !isWalk && line != "" && c.Line != line;

                        if (isTransfer)
                            next.Enqueue((c.To, nextLine, isWalk, c, key));      // bir aktarma daha: sonraki tura
                        else
                            current.Enqueue((c.To, nextLine, isWalk, c, key));   // aynı hat ya da yürüme: bu tura
                    }
                }

                (current, next) = (next, current);   // tur bitti, bir sonraki aktarma sayısına geç
            }

            return null;   // varışa giden yol yok
        }

        private static SearchState Key(string stop, string line, bool walked) => new(stop, line, walked);
    }
}
