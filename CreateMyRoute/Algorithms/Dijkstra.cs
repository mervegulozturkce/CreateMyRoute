using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    public static class Dijkstra
    {
        // En kısa süreli rota; her hat değişikliğine aktarma cezası eklenir.
        //
        // Durum = (durak, o durağa gelinen hat). Aynı durağa farklı hatlarla gelmek farklı durumdur,
        // çünkü sonraki adımda ceza ödenip ödenmeyeceği hangi hatta olduğumuza bağlıdır.
        // Durum sayısı en fazla bağlantı sayısı kadar olduğu için zaman: O(E log E), bellek: O(E)
        //
        // allow: hangi bağlantılar kullanılabilir (null = hepsi), örn. "sadece raylı sistem"
        // cost:  bir bağlantının algoritmaya göre maliyeti (null = süresi), örn. vapuru cazip göstermek için
        public static RouteResult? FindFastest(
            Graph graph,
            string from,
            string to,
            int transferPenaltyMin = RouteResult.TransferMinutes,
            Func<Connection, bool>? allow = null,
            Func<Connection, int>? cost = null)
        {
            if (!graph.HasStop(from) || !graph.HasStop(to))
                return null;
            if (from == to)
                return new RouteResult();

            string startKey = Key(from, "");   // başlangıçta henüz hiçbir hatta değiliz
            var bestTime = new Dictionary<string, int> { [startKey] = 0 };       // şimdiye kadar bulunan en kısa süre
            var cameBy = new Dictionary<string, (Connection Conn, string PrevKey)>();
            var done = new HashSet<string>();                                     // süresi kesinleşen durumlar
            var heap = new MinHeap<(string Stop, string Line)>();
            heap.Push((from, ""), 0);

            string? endKey = null;
            while (!heap.IsEmpty)
            {
                var ((stop, line), time) = heap.Pop();   // henüz kesinleşmemiş en yakın durum
                string key = Key(stop, line);

                if (!done.Add(key))
                    continue;   // aynı durumun daha eski (daha uzun) kaydı, atla

                if (stop == to)
                {
                    endKey = key;   // varışa ilk ulaşan durum en kısa olandır
                    break;
                }

                foreach (var c in graph.GetNeighbors(stop))
                {
                    if (allow != null && !allow(c))
                        continue;   // bu bağlantı türü bu aramada kullanılmıyor

                    // Bir hattan başka bir hatta (yürüme dahil) geçmek aktarmadır.
                    // Yürüyüşten sonra binmek ceza almaz; yürümeye geçerken zaten ödendi.
                    bool isTransfer = line != "" && c.Line != line;
                    int stepCost = cost?.Invoke(c) ?? c.DurationMin;
                    int newTime = time + stepCost + (isTransfer ? transferPenaltyMin : 0);
                    string nextKey = Key(c.To, c.Line);

                    if (!bestTime.TryGetValue(nextKey, out int oldTime) || newTime < oldTime)
                    {
                        bestTime[nextKey] = newTime;   // daha kısa bir yol bulundu
                        cameBy[nextKey] = (c, key);
                        heap.Push((c.To, c.Line), newTime);
                    }
                }
            }

            if (endKey == null)
                return null;   // varışa giden yol yok

            return PathBuilder.Build(cameBy, startKey, endKey);
        }

        private static string Key(string stop, string line) => $"{stop}|{line}";
    }
}
