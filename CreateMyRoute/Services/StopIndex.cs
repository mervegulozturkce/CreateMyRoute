// ============================================================
// StopIndex.cs — yazılan adı gerçek durak adına çevirir (kadikoy → Kadıköy)
// İçindekiler:
//   - Kurucu: durak, gezi yeri ve semt adlarını QuickSort ile bir kez sıralar
//   - Resolve: BinarySearch ile arar, O(log n)
// ============================================================
// kullancısının yazdığı yer isimlerini aslında çevirir, kAdıkÖy => Kadıköy
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Durak adlarının alfabetik sıralı listesi.
    // Kullanıcının yazdığı adı gerçek durak adına çevirir: durak ("kadikoy" → Kadıköy),
    // gezi yeri ("Ayasofya" → Sultanahmet) ya da bölge ("Talatpaşa" → Gültepe).
    public class StopIndex
    {
        // Key: Türkçe karakter / büyük harf farkı silinmiş ad, Name: CSV'deki gerçek ad
        private readonly List<(string Key, string Name)> _sorted;
        public StopIndex(Graph graph, PlaceStore places, AreaStore areas)
        {
            // Durak, gezi yeri ve bölge adlarının hepsi → durak. Aynı ad birden çok yerde varsa durak kazanır.
            var entries = new Dictionary<string, string>();   // normalize ad → gerçek durak adı
            foreach (var stop in graph.Stops)
                entries.TryAdd(Trie.Normalize(stop), stop);
            foreach (var place in places.All)
                entries.TryAdd(Trie.Normalize(place.Name), place.Stop);
            foreach (var (name, stop) in areas.All)
                entries.TryAdd(Trie.Normalize(name), stop);

            _sorted = entries.Select(e => (e.Key, e.Value)).ToList();
            Sorting.QuickSort(_sorted, (a, b) => string.CompareOrdinal(a.Key, b.Key));   // O(n log n), bir kez
        }

        // O(log n): bulunamazsa null
        public string? Resolve(string input)
        {
            string key = Trie.Normalize(input.Trim());
            int i = Searching.BinarySearch(_sorted, key, (item, k) => string.CompareOrdinal(item.Key, k));
            return i >= 0 ? _sorted[i].Name : null;
        }
    }
}
