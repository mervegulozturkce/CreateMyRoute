// ============================================================
// MinHeap.cs — en küçük öncelikli elemanı hep üstte tutan yığın (öncelik kuyruğu)
// İçindekiler:
//   - Push, Pop, Peek: ekle / en küçüğü çıkar / en küçüğe bak, O(log n)
//   - SiftUp, SiftDown, Swap, Grow: yığın düzenini koruyan yardımcılar
//   - Kullanıldığı yer: Dijkstra
// ============================================================
//en küçüğü hep elinde tutan yapı
namespace CreateMyRoute.DataStructures
{
    // Dizi tabanlı ikili min-yığın (öncelik kuyruğu): her zaman en küçük öncelikli eleman en üstte
    // i. elemanın çocukları 2i+1 ve 2i+2, ebeveyni (i-1)/2 konumundadır
    public class MinHeap<T>
    {
        private (T Item, int Priority)[] _items = new (T, int)[16];
        private int _count;

        public int Count => _count;
        public bool IsEmpty => _count == 0;

        // O(log n): sona ekler, sonra yerine oturana kadar yukarı taşır
        public void Push(T item, int priority)
        {
            if (_count == _items.Length)
                Grow();

            _items[_count] = (item, priority);
            SiftUp(_count);
            _count++;
        }

        // O(log n): en küçüğü çıkarır, sondakini tepeye koyup aşağı taşır
        public (T Item, int Priority) Pop()
        {
            if (IsEmpty)
                throw new InvalidOperationException("Yığın boş.");

            var top = _items[0];
            _count--;
            _items[0] = _items[_count];
            _items[_count] = default;
            if (_count > 0)
                SiftDown(0);
            return top;
        }

        // O(1)
        public (T Item, int Priority) Peek()
        {
            if (IsEmpty)
                throw new InvalidOperationException("Yığın boş.");

            return _items[0];
        }

        private void SiftUp(int i)
        {
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (_items[i].Priority >= _items[parent].Priority)
                    break;   // ebeveyn zaten küçük, yerinde

                Swap(i, parent);
                i = parent;
            }
        }

        private void SiftDown(int i)
        {
            while (true)
            {
                int left = 2 * i + 1;
                int right = left + 1;
                int smallest = i;

                if (left < _count && _items[left].Priority < _items[smallest].Priority)
                    smallest = left;
                if (right < _count && _items[right].Priority < _items[smallest].Priority)
                    smallest = right;

                if (smallest == i)
                    break;   // iki çocuktan da küçük, yerinde

                Swap(i, smallest);
                i = smallest;
            }
        }

        private void Swap(int a, int b) => (_items[a], _items[b]) = (_items[b], _items[a]);

        private void Grow()
        {
            var bigger = new (T, int)[_items.Length * 2];
            for (int i = 0; i < _count; i++)
                bigger[i] = _items[i];
            _items = bigger;
        }
    }
}
