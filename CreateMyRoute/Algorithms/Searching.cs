// ============================================================
// Searching.cs — arama algoritması
// İçindekiler:
//   - BinarySearch: sıralı listede ikili arama, O(log n) (StopIndex.Resolve kullanır)
// ============================================================
//binary search (ikili arama) algoritmasının bulunduğu dosya. Searching.cs
//Tek bir metodu var: BinarySearch.Sıralı bir listede aradığın şeyin yerini buluyor.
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
    }
}
