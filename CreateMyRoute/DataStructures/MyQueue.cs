// ============================================================
// MyQueue.cs — bağlı liste tabanlı kuyruk (FIFO)
// İçindekiler:
//   - Enqueue, Dequeue, Peek: sona ekle / baştan çıkar / baştakine bak, O(1)
//   - Kullanıldığı yer: Bfs
// ============================================================
//FIFO var
//Bağlı liste tabanlı kuyruk
//BFS için gerekli - en az duraklı yol

namespace CreateMyRoute.DataStructures
{
    // Bağlı liste tabanlı kuyruk: ilk giren ilk çıkar (FIFO)
    public class MyQueue<T>
    {
        // Kuyruktaki her eleman bir düğümde durur ve bir sonrakini gösterir
        private class Node
        {
            public T Value;
            public Node? Next;

            public Node(T value) => Value = value;
        }

        private Node? _head;   // kuyruğun başı: buradan çıkılır
        private Node? _tail;   // kuyruğun sonu: buraya eklenir
        private int _count;

        public int Count => _count;
        public bool IsEmpty => _count == 0;

        // O(1): sona ekler
        public void Enqueue(T item)
        {
            var node = new Node(item);

            if (_tail == null)
            {
                _head = node;   // kuyruk boştu, ilk eleman hem baş hem son
                _tail = node;
            }
            else
            {
                _tail.Next = node;
                _tail = node;
            }

            _count++;
        }

        // O(1): baştan çıkarır
        public T Dequeue()
        {
            if (_head == null)
                throw new InvalidOperationException("Kuyruk boş.");

            T value = _head.Value;
            _head = _head.Next;

            if (_head == null)
                _tail = null;   // son eleman da çıktı, kuyruk boşaldı

            _count--;
            return value;
        }

        // O(1): baştakini çıkarmadan döndürür
        public T Peek()
        {
            if (_head == null)
                throw new InvalidOperationException("Kuyruk boş.");

            return _head.Value;
        }
    }
}
