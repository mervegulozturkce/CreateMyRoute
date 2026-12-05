// ============================================================
// SortingSearchingTests.cs — sıralama ve arama algoritmalarının testleri
// İçindekiler:
//   - MergeSort / QuickSort: .NET'in kendi sıralamasıyla aynı sonuç (rastgele, sıralı, ters, hepsi eşit, boş, tek eleman)
//   - MergeSort kararlılığı: eşit elemanların sırası korunur
//   - BinarySearch: her elemanı bulur, olmayana -1 döner, boş listede -1
// ============================================================
using CreateMyRoute.Algorithms;

namespace CreateMyRoute.Tests
{
    public class SortingTests
    {
        // Farklı girdi türleri: quick sort'un en kötü durumu sıralı / eşit girdide çıkar
        public static IEnumerable<object[]> Inputs()
        {
            var random = new Random(7);
            yield return new object[] { "rastgele", Enumerable.Range(0, 10_000).Select(_ => random.Next(1000)).ToList() };
            yield return new object[] { "sıralı", Enumerable.Range(0, 10_000).ToList() };
            yield return new object[] { "ters sıralı", Enumerable.Range(0, 10_000).Reverse().ToList() };
            yield return new object[] { "hepsi eşit", Enumerable.Repeat(5, 10_000).ToList() };
            yield return new object[] { "boş", new List<int>() };
            yield return new object[] { "tek eleman", new List<int> { 42 } };
        }

        [Theory]
        [MemberData(nameof(Inputs))]
        public void MergeSort_DoğruSıralar_GirdiyeDokunmaz(string kind, List<int> input)
        {
            _ = kind;   // Test Gezgini'nde hangi girdi olduğu görünsün diye
            var original = new List<int>(input);
            var expected = input.OrderBy(x => x).ToList();

            var sorted = Sorting.MergeSort(input, (a, b) => a.CompareTo(b));

            Assert.Equal(expected, sorted);
            Assert.Equal(original, input);   // merge sort yeni liste döndürür
        }

        [Theory]
        [MemberData(nameof(Inputs))]
        public void QuickSort_DoğruSıralar(string kind, List<int> input)
        {
            _ = kind;
            var expected = input.OrderBy(x => x).ToList();

            Sorting.QuickSort(input, (a, b) => a.CompareTo(b));   // yerinde sıralar

            Assert.Equal(expected, input);
        }

        [Fact]
        public void MergeSort_Kararlıdır_EşitlerinSırasıKorunur()
        {
            // (puan, ilk sıra): puana göre sıralanınca aynı puanlılar ilk sıralarını korumalı
            var random = new Random(3);
            var items = Enumerable.Range(0, 5000).Select(i => (Score: random.Next(10), Order: i)).ToList();

            var sorted = Sorting.MergeSort(items, (a, b) => a.Score.CompareTo(b.Score));

            for (int i = 1; i < sorted.Count; i++)
                if (sorted[i].Score == sorted[i - 1].Score)
                    Assert.True(sorted[i - 1].Order < sorted[i].Order);
        }
    }

    public class SearchingTests
    {
        private static int Compare(int item, int key) => item.CompareTo(key);

        [Fact]
        public void BinarySearch_HerElemanınYeriniBulur()
        {
            var sorted = Enumerable.Range(0, 1000).Select(i => i * 3).ToList();   // 0, 3, 6, ...

            for (int i = 0; i < sorted.Count; i++)
                Assert.Equal(i, Searching.BinarySearch(sorted, sorted[i], Compare));
        }

        [Theory]
        [InlineData(-5)]     // en küçükten küçük
        [InlineData(4)]      // iki elemanın arası
        [InlineData(3000)]   // en büyükten büyük
        public void BinarySearch_OlmayanEleman_EksiBirDöner(int key)
        {
            var sorted = Enumerable.Range(0, 1000).Select(i => i * 3).ToList();

            Assert.Equal(-1, Searching.BinarySearch(sorted, key, Compare));
        }

        [Fact]
        public void BinarySearch_BoşListe_EksiBirDöner()
        {
            Assert.Equal(-1, Searching.BinarySearch(new List<int>(), 1, Compare));
        }
    }
}
