using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Durak adlarının alfabetik sıralı listesi.
    // Kullanıcının yazdığı adı ("kadikoy", "ÜSKÜDAR") gerçek durak adına ("Kadıköy", "Üsküdar") çevirir.
    public class StopIndex
    {
        // Key: Türkçe karakter / büyük harf farkı silinmiş ad, Name: CSV'deki gerçek ad
        private readonly List<(string Key, string Name)> _sorted;

        public StopIndex(Graph graph)
        {
            _sorted = graph.Stops.Select(s => (Trie.Normalize(s), s)).ToList();
            Sorting.QuickSort(_sorted, (a, b) => string.CompareOrdinal(a.Key, b.Key));   // O(n log n), bir kez
            Names = _sorted.Select(x => x.Name).ToList();
        }

        // Alfabetik sıralı durak adları (ekrandaki listeler için)
        public IReadOnlyList<string> Names { get; }

        // O(log n): bulunamazsa null
        public string? Resolve(string input)
        {
            string key = Trie.Normalize(input.Trim());
            int i = Searching.BinarySearch(_sorted, key, (item, k) => string.CompareOrdinal(item.Key, k));
            return i >= 0 ? _sorted[i].Name : null;
        }
    }
}
