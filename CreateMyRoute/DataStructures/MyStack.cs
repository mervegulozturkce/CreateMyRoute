// ============================================================
// MyStack.cs — dizi tabanlı yığın (LIFO)
// İçindekiler:
//   - Push, Pop, Peek: yığın işlemleri, O(1) (Push dolunca büyür: amortize O(1))
//   - ToArray, Clear: kopyalama / temizleme, O(n)
//   - Kullanıldığı yerler: PathBuilder (yolu ters çevirme), SearchHistory (geri al / yinele)
// ============================================================
//LIFO var
//Dizi tabanlı yığın
//Yolu toparlamak için (PathBuilder) lazım
namespace CreateMyRoute.DataStructures
{
    // Dizi tabanlı yığın: son giren ilk çıkar (LIFO)
    public class MyStack<T>
    {
        private T[] _items = new T[4];
        private int _count;

        public int Count => _count;
        public bool IsEmpty => _count == 0;

        // O(1) ortalama: dizi dolunca 2 katına büyür (o an O(n))
        public void Push(T item)
        {
            if (_count == _items.Length)
                Grow();

            _items[_count] = item;
            _count++;
        }

        // O(1)
        public T Pop()
        {
            if (IsEmpty)
                throw new InvalidOperationException("Yığın boş.");

            _count--;
            T item = _items[_count];
            _items[_count] = default!;   // referansı bırak, bellek temizlenebilsin
            return item;
        }

        // O(1): en üstteki elemanı çıkarmadan döndürür
        public T Peek()
        {
            if (IsEmpty)
                throw new InvalidOperationException("Yığın boş.");

            return _items[_count - 1];
        }

        // O(n): alttan üste doğru kopya (yığını kaydetmek için)
        public T[] ToArray()
        {
            var copy = new T[_count];
            for (int i = 0; i < _count; i++)
                copy[i] = _items[i];
            return copy;
        }

        // O(n)
        public void Clear()
        {
            Array.Clear(_items, 0, _count);
            _count = 0;
        }

        private void Grow()
        {
            var bigger = new T[_items.Length * 2];
            for (int i = 0; i < _count; i++)
                bigger[i] = _items[i];
            _items = bigger;
        }
    }
}