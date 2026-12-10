// ============================================================
// Searching.cs — arama algoritmaları
// İçindekiler:
//   - BinarySearch: sıralı listede ikili arama, O(log n) (StopIndex.Resolve kullanır)
//   - LowerBound: verilen değerden küçük olmayan ilk eleman, O(log n) (Timetable.Next: durağa gelen ilk araç)
// ============================================================
//binary search (ikili arama) algoritmasının bulunduğu dosya. Searching.cs
//BinarySearch sıralı bir listede aradığın şeyin yerini buluyor; LowerBound aranan yoksa ondan sonraki ilkini.
namespace CreateMyRoute.Algorithms
{
    public static class Searching
    {
        // Binary search: sıralı listede ortaya bak, aranan küçükse sol yarıda, büyükse sağ yarıda devam et.
        // Her adımda arama alanı yarıya iner. Zaman: O(log n), bellek: O(1). Bulamazsa -1 döner.
        // compare(eleman, anahtar): eleman anahtardan küçükse < 0, eşitse 0, büyükse > 0
        public static int BinarySearch<T, TKey>(List<T> sorted, TKey key, Func<T, TKey, int> compare)
        {
            int low = 0;
            int high = sorted.Count - 1;

            while (low <= high)
            {
                int mid = low + (high - low) / 2;   // (low + high) / 2 çok büyük sayılarda taşabilir
                int c = compare(sorted[mid], key);

                if (c == 0)
                    return mid;
                if (c < 0)
                    low = mid + 1;    // aranan sağ yarıda
                else
                    high = mid - 1;   // aranan sol yarıda
            }

            return -1;
        }

        // Alt sınır: sıralı listede key'den küçük olmayan ilk elemanın yeri (hepsi küçükse sorted.Count).
        // "Durağa 14:07'de vardım, gelen ilk araç?" sorusu: 14:07'de araç olmayabilir, ondan sonraki ilki istenir.
        // BinarySearch ile aynı yarıya bölme; eşit bulunca durmaz, solda daha erken eşit var mı diye bakmaya devam eder.
        // Zaman: O(log n), bellek: O(1)
        public static int LowerBound(List<int> sorted, int key)
        {
            int low = 0;
            int high = sorted.Count;   // cevap [low, high] aralığında

            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (sorted[mid] < key)
                    low = mid + 1;    // mid ve solu key'den küçük: cevap sağda
                else
                    high = mid;       // mid aday, solunda daha erken aday olabilir
            }

            return low;
        }
    }
}
