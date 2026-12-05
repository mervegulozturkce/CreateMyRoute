// ============================================================
// Trie.cs — ön ek ağacı, durak adı otomatik tamamlama
// İçindekiler:
//   - Insert, Contains, StartsWith: ad ekle / var mı / ön eke uyan adlar
//   - Normalize: Türkçe karakter ve büyük harf farkını siler (kAdıkÖy → kadikoy)
//   - InsertKey, Find, Collect: ağaçta gezinen yardımcılar
// ============================================================
//Kullanıcı "Nereden" kutusuna yazmaya başlıyor: ka. Altta hemen öneriler
//çıkmalı: Kadıköy, Kabataş, Karaköy, Kartal, Kazlıçeşme... Her harf
//basışında bu tekrar ediyor: kad yazınca Kadıköy, Kadırga... kalıyor.
using System.Globalization;
using System.Text;

namespace CreateMyRoute.DataStructures
{
    // Ön ek ağacı: durak adlarında otomatik tamamlama için.
    // Her düğüm bir harfi temsil eder; kökten bir düğüme giden yol bir ön eki oluşturur.
    public class Trie
    {
        private class Node
        {
            public Dictionary<char, Node> Children { get; } = new();
            public List<string> Names { get; } = new();   // bu düğümde biten anahtarlara ait gerçek durak adları
        }

        private static readonly CultureInfo Turkish = new("tr-TR");
        private readonly Node _root = new();

        public int NameCount { get; private set; }

        // Adı hem baştan hem de her kelimenin başından ekler:
        // "Sabiha Gökçen Havalimanı" → "sabiha...", "gokcen..." ve "havalimani..." ile bulunur.
        // Zaman: O(L · w)  (L = ad uzunluğu, w = kelime sayısı)
        public void Insert(string name)
        {
            string key = Normalize(name);
            for (int i = 0; i < key.Length; i++)
            {
                bool wordStart = i == 0 || key[i - 1] == ' ' || key[i - 1] == '-';
                if (wordStart)
                    InsertKey(key.Substring(i), name);
            }
            NameCount++;
        }

        // Zaman: O(L)
        public bool Contains(string name)
        {
            var node = Find(Normalize(name));
            return node != null && node.Names.Contains(name);
        }

        // Ön eki yazılan durak adlarını döndürür (en fazla limit kadar).
        // Zaman: O(P + M)  (P = ön ek uzunluğu, M = gezilen düğüm sayısı)
        public List<string> StartsWith(string prefix, int limit = 10)
        {
            var results = new List<string>();
            string key = Normalize(prefix.Trim());
            if (key.Length == 0)
                return results;

            var node = Find(key);
            if (node != null)
                Collect(node, results, new HashSet<string>(), limit);
            return results;
        }

        // Büyük/küçük harf ve Türkçe karakter farkını yok sayar: "USKUDAR", "üsküdar" → "uskudar"
        public static string Normalize(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char ch in text.ToLower(Turkish))
            {
                sb.Append(ch switch
                {
                    'ı' => 'i',
                    'ö' => 'o',
                    'ü' => 'u',
                    'ş' => 's',
                    'ç' => 'c',
                    'ğ' => 'g',
                    _ => ch
                });
            }
            return sb.ToString();
        }

        private void InsertKey(string key, string name)
        {
            var node = _root;
            foreach (char ch in key)
            {
                if (!node.Children.TryGetValue(ch, out var next))
                {
                    next = new Node();
                    node.Children[ch] = next;
                }
                node = next;
            }
            node.Names.Add(name);
        }

        private Node? Find(string key)
        {
            var node = _root;
            foreach (char ch in key)
            {
                if (!node.Children.TryGetValue(ch, out var next))
                    return null;   // bu ön eke sahip ad yok
                node = next;
            }
            return node;
        }

        // Düğümün altındaki tüm adları derinlik öncelikli toplar
        private static void Collect(Node node, List<string> results, HashSet<string> seen, int limit)
        {
            foreach (var name in node.Names)
            {
                if (results.Count >= limit)
                    return;
                if (seen.Add(name))   // aynı ad birden çok kelimeden bulunabilir, bir kez ekle
                    results.Add(name);
            }

            foreach (var child in node.Children.Values)
            {
                if (results.Count >= limit)
                    return;
                Collect(child, results, seen, limit);
            }
        }
    }
}
