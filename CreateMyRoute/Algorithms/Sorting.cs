// ============================================================
// Sorting.cs — iki sıralama algoritması
// İçindekiler:
//   - MergeSort: kararlı birleştirmeli sıralama, O(n log n) (rotaları ölçütlere göre sıralar)
//   - QuickSort: hızlı sıralama, ortalama O(n log n) (durak adlarını bir kez sıralar)
//   - Merge, Partition, Swap: yardımcı metotlar
// ============================================================
//merge sort ve quick sort algoritmalarını içerir.

namespace CreateMyRoute.Algorithms
{
    public static class Sorting
    {
        // Merge sort: listeyi ikiye böl, her yarıyı sırala, sıralı yarıları birleştir.
        // Kararlıdır (eşit elemanların sırası korunur). Zaman: her durumda O(n log n), bellek: O(n)
        // Kullanım: rotaları seçilen ölçüte göre sıralamak (eşitlikte süre sırası korunsun diye)
        public static List<T> MergeSort<T>(List<T> items, Comparison<T> compare)
        {
            if (items.Count <= 1)
                return new List<T>(items);

            int mid = items.Count / 2;
            var left = MergeSort(items.GetRange(0, mid), compare);
            var right = MergeSort(items.GetRange(mid, items.Count - mid), compare);
            return Merge(left, right, compare);
        }

        // Quick sort: bir pivot seç, küçükleri soluna büyükleri sağına at, iki tarafı ayrı sırala.
        // Yerinde sıralar. Zaman: ortalama O(n log n), en kötü O(n²); bellek: O(log n)
        // Kullanım: durak adlarını binary search için alfabetik sıralamak
        public static void QuickSort<T>(List<T> items, Comparison<T> compare) =>
            QuickSort(items, 0, items.Count - 1, compare);

        private static List<T> Merge<T>(List<T> left, List<T> right, Comparison<T> compare)
        {
            var result = new List<T>(left.Count + right.Count);
            int i = 0, j = 0;

            while (i < left.Count && j < right.Count)
            {
                // "<=": eşitlikte soldakini al → kararlılık buradan gelir
                if (compare(left[i], right[j]) <= 0)
                    result.Add(left[i++]);
                else
                    result.Add(right[j++]);
            }

            while (i < left.Count)
                result.Add(left[i++]);
            while (j < right.Count)
                result.Add(right[j++]);

            return result;
        }

        private static void QuickSort<T>(List<T> items, int low, int high, Comparison<T> compare)
        {
            while (low < high)
            {
                int p = Partition(items, low, high, compare);

                // Küçük tarafı özyinelemeyle, büyük tarafı döngüyle sırala → çağrı derinliği O(log n) kalır
                if (p - low < high - p)
                {
                    QuickSort(items, low, p - 1, compare);
                    low = p + 1;
                }
                else
                {
                    QuickSort(items, p + 1, high, compare);
                    high = p - 1;
                }
            }
        }

        // Lomuto bölümleme. Pivot ortadaki eleman: zaten sıralı girdide en kötü duruma (O(n²)) düşmemek için
        private static int Partition<T>(List<T> items, int low, int high, Comparison<T> compare)
        {
            int mid = low + (high - low) / 2;
            Swap(items, mid, high);
            T pivot = items[high];

            int i = low;
            for (int j = low; j < high; j++)
            {
                if (compare(items[j], pivot) < 0)
                {
                    Swap(items, i, j);
                    i++;
                }
            }

            Swap(items, i, high);   // pivotu yerine koy
            return i;
        }

        private static void Swap<T>(List<T> items, int a, int b) => (items[a], items[b]) = (items[b], items[a]);
    }
}
