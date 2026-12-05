// ============================================================
// DataStructureTests.cs — kendi yazdığımız veri yapılarının testleri
// İçindekiler:
//   - MyStackTests: LIFO sırası, büyüme, boş yığın hatası, ToArray, Clear
//   - MyQueueTests: FIFO sırası, boş kuyruk hatası, boşalıp tekrar dolma
//   - MinHeapTests: hep en küçüğü verir (rastgele 10.000 sayı), Peek, boş yığın hatası
//   - TrieTests: önek arama, Türkçe karakter / büyük harf farkı, kelime başından arama, sınır
// ============================================================
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Tests
{
    public class MyStackTests
    {
        [Fact]
        public void Pop_SonEklenenÖnceÇıkar()
        {
            var stack = new MyStack<int>();
            stack.Push(1);
            stack.Push(2);
            stack.Push(3);

            Assert.Equal(3, stack.Pop());
            Assert.Equal(2, stack.Pop());
            Assert.Equal(1, stack.Pop());
            Assert.True(stack.IsEmpty);
        }

        [Fact]
        public void Push_DiziDolunca_BüyürVeHiçbirElemanKaybolmaz()
        {
            var stack = new MyStack<int>();   // başlangıç kapasitesi 4
            for (int i = 0; i < 1000; i++)
                stack.Push(i);

            Assert.Equal(1000, stack.Count);
            for (int i = 999; i >= 0; i--)
                Assert.Equal(i, stack.Pop());
        }

        [Fact]
        public void Peek_ElemanıÇıkarmaz()
        {
            var stack = new MyStack<string>();
            stack.Push("a");

            Assert.Equal("a", stack.Peek());
            Assert.Equal(1, stack.Count);
        }

        [Fact]
        public void BoşYığından_PopVePeek_HataVerir()
        {
            var stack = new MyStack<int>();

            Assert.Throws<InvalidOperationException>(() => stack.Pop());
            Assert.Throws<InvalidOperationException>(() => stack.Peek());
        }

        [Fact]
        public void ToArray_AlttanÜsteSıralıKopyaVerir_Clear_Boşaltır()
        {
            var stack = new MyStack<int>();
            stack.Push(1);
            stack.Push(2);

            Assert.Equal(new[] { 1, 2 }, stack.ToArray());

            stack.Clear();
            Assert.True(stack.IsEmpty);
        }
    }

    public class MyQueueTests
    {
        [Fact]
        public void Dequeue_İlkEklenenÖnceÇıkar()
        {
            var queue = new MyQueue<int>();
            queue.Enqueue(1);
            queue.Enqueue(2);
            queue.Enqueue(3);

            Assert.Equal(1, queue.Dequeue());
            Assert.Equal(2, queue.Dequeue());
            Assert.Equal(3, queue.Dequeue());
            Assert.True(queue.IsEmpty);
        }

        [Fact]
        public void BoşalanKuyruk_TekrarDoğruÇalışır()
        {
            var queue = new MyQueue<int>();
            queue.Enqueue(1);
            queue.Dequeue();
            queue.Enqueue(2);   // son düğüm de sıfırlanmış olmalı
            queue.Enqueue(3);

            Assert.Equal(2, queue.Peek());
            Assert.Equal(2, queue.Dequeue());
            Assert.Equal(3, queue.Dequeue());
        }

        [Fact]
        public void BoşKuyruktan_DequeueVePeek_HataVerir()
        {
            var queue = new MyQueue<int>();

            Assert.Throws<InvalidOperationException>(() => queue.Dequeue());
            Assert.Throws<InvalidOperationException>(() => queue.Peek());
        }
    }

    public class MinHeapTests
    {
        [Fact]
        public void Pop_HepEnKüçüğüVerir_Rastgele10000Sayı()
        {
            var random = new Random(42);   // sabit tohum: test her seferinde aynı sayılarla çalışır
            var numbers = Enumerable.Range(0, 10_000).Select(_ => random.Next(1_000_000)).ToList();
            var heap = new MinHeap<int>();
            foreach (var n in numbers)
                heap.Push(n, n);

            var popped = new List<int>();
            while (!heap.IsEmpty)
                popped.Add(heap.Pop().Priority);

            numbers.Sort();
            Assert.Equal(numbers, popped);
        }

        [Fact]
        public void Peek_EnKüçüğüÇıkarmadanGösterir()
        {
            var heap = new MinHeap<string>();
            heap.Push("orta", 5);
            heap.Push("küçük", 1);
            heap.Push("büyük", 9);

            Assert.Equal("küçük", heap.Peek().Item);
            Assert.Equal(3, heap.Count);
        }

        [Fact]
        public void BoşYığından_PopVePeek_HataVerir()
        {
            var heap = new MinHeap<int>();

            Assert.Throws<InvalidOperationException>(() => heap.Pop());
            Assert.Throws<InvalidOperationException>(() => heap.Peek());
        }
    }

    public class TrieTests
    {
        private static Trie Build()
        {
            var trie = new Trie();
            foreach (var name in new[] { "Kadıköy", "Kabataş", "Karaköy", "Kartal", "Sabiha Gökçen Havalimanı", "Üsküdar" })
                trie.Insert(name);
            return trie;
        }

        [Fact]
        public void StartsWith_ÖnekeUyanAdlarıVerir()
        {
            var result = Build().StartsWith("ka");

            Assert.Equal(new[] { "Kabataş", "Kadıköy", "Karaköy", "Kartal" }, result.OrderBy(x => x));
        }

        [Theory]
        [InlineData("KADIK")]
        [InlineData("kadik")]
        [InlineData("kAdIkÖ")]
        public void StartsWith_BüyükHarfVeTürkçeKarakterFarkınıYokSayar(string prefix)
        {
            Assert.Equal(new[] { "Kadıköy" }, Build().StartsWith(prefix));
        }

        [Fact]
        public void StartsWith_KelimeninBaşındanDaBulur()
        {
            Assert.Equal(new[] { "Sabiha Gökçen Havalimanı" }, Build().StartsWith("gokcen"));
            Assert.Equal(new[] { "Sabiha Gökçen Havalimanı" }, Build().StartsWith("havali"));
        }

        [Fact]
        public void StartsWith_SınırKadarSonuçVerir_BilinmeyenÖnekBoşDöner()
        {
            Assert.Equal(2, Build().StartsWith("ka", limit: 2).Count);
            Assert.Empty(Build().StartsWith("xyz"));
            Assert.Empty(Build().StartsWith("   "));
        }

        [Fact]
        public void Contains_EklenenAdıBulur_EklenmeyeniBulmaz()
        {
            var trie = Build();

            Assert.True(trie.Contains("Üsküdar"));
            Assert.False(trie.Contains("Beşiktaş"));
            Assert.False(trie.Contains("Kad"));   // önek, ad değil
        }

        [Fact]
        public void Normalize_TürkçeKarakterleriSadeleştirir()
        {
            Assert.Equal("uskudar kadikoy cagaloglu", Trie.Normalize("ÜSKÜDAR Kadıköy Cağaloğlu"));
        }
    }
}
