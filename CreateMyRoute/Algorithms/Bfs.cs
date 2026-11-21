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
    }
}
