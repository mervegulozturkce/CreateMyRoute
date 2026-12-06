// ============================================================
// Dijkstra.cs — en kısa süreli rota (MinHeap kullanır)
// İçindekiler:
//   - FindFastest: iki durak arası en hızlı rota; aktarma cezası, allow (hangi bağlantılar), cost (maliyet) ayarlanabilir
//   - AllTimesFrom: bir duraktan bütün duraklara en kısa süre (gezi planı için)
//   - Key: (durak, hat, yürüyerek mi gelindi) durumunun anahtarı
// Art arda iki yürüme yok (kullanıcının kararı): yürüme en fazla 10 dk'lık tek parça, sonra bir araca binilir
// ============================================================
//BFS adım sayıyordu, Dijkstra süre sayar (saniye; aktarma cezası dakika olarak verilir, saniyeye çevrilir)
//Henüz kesinleşmemiş durakların içinden, başlangıca en yakın olanı al. Onun süresi artık kesindir. Komşularına "benim üzerimden gelirsen şu kadar sürer" diye haber ver. Tekrarla.
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Algorithms
{
    public static class Dijkstra
    {
        // En kısa süreli rota; her hat değişikliğine aktarma cezası eklenir.
        //
        // Durum = (durak, o durağa gelinen hat, yürüyerek mi gelindi). Aynı durağa farklı hatlarla gelmek farklı durumdur,
        // çünkü sonraki adımda ceza ödenip ödenmeyeceği hangi hatta olduğumuza bağlıdır. Yürüyerek gelinen durumdan
        // yeniden yürünemez (iki kısa yürüyüş birleşip 10 dk sınırını aşmasın).
        // Durum sayısı en fazla bağlantı sayısı kadar olduğu için zaman: O(E log E), bellek: O(E)
        //
        // allow: hangi bağlantılar kullanılabilir (null = hepsi), örn. "sadece raylı sistem"
        // cost:  bir bağlantının algoritmaya göre maliyeti, saniye (null = süresi), örn. vapuru cazip göstermek için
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

            int penalty = transferPenaltyMin * 60;
            string startKey = Key(from, "", false);   // başlangıçta henüz hiçbir hatta değiliz
            var bestTime = new Dictionary<string, int> { [startKey] = 0 };       // şimdiye kadar bulunan en kısa süre
            var cameBy = new Dictionary<string, (Connection Conn, string PrevKey)>();
            var done = new HashSet<string>();                                     // süresi kesinleşen durumlar
            var heap = new MinHeap<(string Stop, string Line, bool Walked)>();
            heap.Push((from, "", false), 0);

            string? endKey = null;
            while (!heap.IsEmpty)
            {
                var ((stop, line, walked), time) = heap.Pop();   // henüz kesinleşmemiş en yakın durum
                string key = Key(stop, line, walked);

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

                    // Aktarma = araçtan inip farklı hatta bir araca binmek. Yürüme hat sayılmaz:
                    // yürürken en son binilen hat akılda kalır (RouteResult.TransferCount ile aynı kural).
                    bool isWalk = c.Line == "";
                    if (isWalk && walked)
                        continue;   // art arda ikinci yürüme yok
                    string nextLine = isWalk ? line : c.Line;
                    bool isTransfer = !isWalk && line != "" && c.Line != line;
                    int stepCost = cost?.Invoke(c) ?? c.DurationSec;
                    int newTime = time + stepCost + (isTransfer ? penalty : 0);
                    string nextKey = Key(c.To, nextLine, isWalk);

                    if (!bestTime.TryGetValue(nextKey, out int oldTime) || newTime < oldTime)
                    {
                        bestTime[nextKey] = newTime;   // daha kısa bir yol bulundu
                        cameBy[nextKey] = (c, key);
                        heap.Push((c.To, nextLine, isWalk), newTime);
                    }
                }
            }

            if (endKey == null)
                return null;   // varışa giden yol yok

            return PathBuilder.Build(cameBy, startKey, endKey);
        }

        // Tek bir başlangıçtan BÜTÜN duraklara en kısa süre (aktarma cezası dahil).
        // FindFastest ile aynı algoritma; farkı, varışta durmayıp tüm grafı gezmesi.
        // Gezi planında kullanılır: "her yer başlangıca / varışa kaç dakika?" sorusunu tek seferde cevaplar.
        // Hesap saniyeyle yapılır, sonuç dakikaya yuvarlanır (RouteResult.EstimatedMinutes ile aynı).
        // Zaman: O(E log E), bellek: O(E)
        public static Dictionary<string, int> AllTimesFrom(Graph graph, string from, int transferPenaltyMin = RouteResult.TransferMinutes)
        {
            var result = new Dictionary<string, int>();   // durak → en kısa süre (saniye)
            if (!graph.HasStop(from))
                return result;

            int penalty = transferPenaltyMin * 60;

            var bestTime = new Dictionary<string, int> { [Key(from, "", false)] = 0 };
            var done = new HashSet<string>();
            var heap = new MinHeap<(string Stop, string Line, bool Walked)>();
            heap.Push((from, "", false), 0);

            while (!heap.IsEmpty)
            {
                var ((stop, line, walked), time) = heap.Pop();
                if (!done.Add(Key(stop, line, walked)))
                    continue;

                // Bir durağa ilk kesinleşen durum (hangi hatla gelinirse gelinsin) o durağın en kısasıdır
                result.TryAdd(stop, time);

                foreach (var c in graph.GetNeighbors(stop))
                {
                    bool isWalk = c.Line == "";
                    if (isWalk && walked)
                        continue;   // art arda ikinci yürüme yok
                    string nextLine = isWalk ? line : c.Line;
                    bool isTransfer = !isWalk && line != "" && c.Line != line;
                    int newTime = time + c.DurationSec + (isTransfer ? penalty : 0);
                    string nextKey = Key(c.To, nextLine, isWalk);

                    if (!bestTime.TryGetValue(nextKey, out int oldTime) || newTime < oldTime)
                    {
                        bestTime[nextKey] = newTime;
                        heap.Push((c.To, nextLine, isWalk), newTime);
                    }
                }
            }

            return result.ToDictionary(r => r.Key, r => Connection.Minutes(r.Value));
        }

        private static string Key(string stop, string line, bool walked) => $"{stop}|{line}|{(walked ? "y" : "")}";
    }
}
