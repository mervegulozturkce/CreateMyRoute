// ============================================================
// BestOrder.cs — gezi rotasında yerlere en kısa sırayla uğrama
// İçindekiler:
//   - Find: bütün uğrama sıralarını dener, yarım sıra en iyiden uzunsa keser (dal ve sınır, rekürsif)
//   - Kullanıldığı yer: TourPlanner.PlanTour (en fazla 5 yer, 5! = 120 sıra)
// ============================================================
//bütün sıraları dener ama akıllıca: en kısa yolu veren uğrama sırasını bulur

namespace CreateMyRoute.Algorithms
{
    // Seçilen yerlere hangi sırayla uğranırsa yol en kısa olur?
    // Bu, Gezgin Satıcı Problemi'nin (TSP) bir türüdür; genel çözümü çok zordur.
    // Biz en fazla 5 yerle sınırladığımız için bütün sıralamaları deneyebiliriz (5! = 120).
    // "Dal ve sınır" (branch and bound): yarım bir sıralama bile en iyiden uzunsa devam edilmez.
    // Zaman: O(k! · k) en kötü, bellek: O(k)
    public static class BestOrder
    {
        // times[i, j]: i. noktadan j. noktaya süre.
        // 0 = başlangıç, 1..k = yerler, k+1 = varış.
        // Döner: yerlerin uğranma sırası (1..k indeksleri)
        public static int[] Find(int[,] times, int placeCount)
        {
            int end = placeCount + 1;
            var current = new int[placeCount];
            var used = new bool[placeCount + 1];
            var best = new int[placeCount];
            int bestCost = int.MaxValue;

            void Search(int depth, int last, int costSoFar)
            {
                if (costSoFar >= bestCost)
                    return;   // bu dal zaten en iyiden kötü, kes

                if (depth == placeCount)
                {
                    int total = costSoFar + times[last, end];
                    if (total < bestCost)
                    {
                        bestCost = total;
                        current.CopyTo(best, 0);
                    }
                    return;
                }

                for (int next = 1; next <= placeCount; next++)
                {
                    if (used[next])
                        continue;

                    used[next] = true;
                    current[depth] = next;
                    Search(depth + 1, next, costSoFar + times[last, next]);
                    used[next] = false;   // geri al, başka sıralamayı dene (backtracking)
                }
            }

            Search(0, 0, 0);
            return best;
        }
    }
}
