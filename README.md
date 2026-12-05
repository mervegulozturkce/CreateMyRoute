# CreateMyRoute: İstanbul Toplu Taşıma Rota Planlayıcı

İstanbul'da iki nokta arasında toplu taşıma rotası bulan web uygulaması. Rota hesaplamak için hazır bir servis kullanılmıyor; graf, BFS, Dijkstra, Trie, sıralama ve arama algoritmaları projede elle yazıldı.

- **Teknoloji:** ASP.NET Core Razor Pages, .NET 10, C#
- **Veri:** 791 durak, 1052 bağlantı (metro, Marmaray, metrobüs, tramvay, vapur, otobüs, füniküler, teleferik, yürüme), 100 gezi yeri, 34 semt

## Nasıl çalıştırılır?

1. `CreateMyRoute.slnx` dosyasını Visual Studio ile aç.
2. **F5**'e bas. Tarayıcıda ana sayfa açılır.
3. Konsolda `Graf yüklendi: 791 durak, 1052 bağlantı` yazısı görünür.

**Yapay zekâ (isteğe bağlı):** Listede olmayan bir yer yazılınca en yakın durağı Gemini'ye sorar. Anahtar koda yazılmaz; **User Secrets**'ta `Gemini:ApiKey1` adıyla durur (projeye sağ tık → *Manage User Secrets*). Anahtar yoksa uygulama yapay zekâ olmadan çalışır.

## Özellikler

- **Rota kartları:** Aynı yolculuk için farklı stratejilerle rotalar bulunur, her ölçütün en iyisi ayrı kartta gösterilir.
- **7 sıralama ölçütü:** En kısa süre, en az aktarma, en az durak, en az ulaşım aracı türü, en az yürüme, trafiksiz (en çok raylı sistem), manzaralı (en çok vapur).
- **Yazarken öneri:** "ka" yazınca Kadıköy, Kabataş, Karaköy... önerilir.
- **Esnek arama:** Durak, gezi yeri ("Ayasofya") ya da semt adı ("Talatpaşa") yazılabilir; büyük/küçük harf ve Türkçe karakter farkı önemsizdir.
- **Gezi planı:** Güzergâha yakın müze, park vb. önerilir; seçilen yerlere en kısa sırayla uğranır.
- **Geri al / yinele:** Aramalar arasında tarayıcıdaki geri-ileri gibi gezinme.
- **Favoriler:** Rotalar JSON dosyasına kaydedilir.

## Klasör yapısı

| Klasör | İçerik |
|---|---|
| `DataStructures/` | Kendi yazdığımız veri yapıları: `Graph`, `MyStack`, `MyQueue`, `MinHeap`, `Trie` |
| `Algorithms/` | `Bfs`, `Dijkstra`, `PathBuilder`, `Sorting` (merge sort, quick sort), `Searching` (binary search), `BestOrder` |
| `Services/` | CSV/JSON okuma-yazma, rota ve gezi planlama, arama geçmişi, yapay zekâ |
| `Models/` | `Connection`, `RouteResult`, `RouteLeg`, `RouteQuery`, `Place`... |
| `Pages/` | `Index` (arama formu), `Result` (rota kartları) |
| `Data/` | `duraklar.csv`, `baglantilar.csv`, `yerler.csv`, `semtler.csv` |
| `tools/gen.py` | Durak ve bağlantı CSV'lerini üreten Python betiği |

## Ödev gereksinimleri nerede?

| Gereksinim | Dosya | Nerede kullanılıyor |
|---|---|---|
| Trie | `DataStructures/Trie.cs` | Yazarken durak önerisi |
| BFS | `Algorithms/Bfs.cs` | En az duraklı rota |
| Dijkstra | `Algorithms/Dijkstra.cs` | En hızlı rota (aktarma cezalı), gezi süreleri |
| Merge sort | `Algorithms/Sorting.cs` | Rotaları ölçüte göre sıralamak (kararlı olduğu için) |
| Quick sort | `Algorithms/Sorting.cs` | Durak adlarını alfabetik sıralamak |
| Binary search | `Algorithms/Searching.cs` | Yazılan adı gerçek durak adına çevirmek (`StopIndex`) |
| Stack | `DataStructures/MyStack.cs` | Rotayı sondan başa toplayıp düzeltmek (`PathBuilder`), geri al / yinele (`SearchHistory`) |
| Queue | `DataStructures/MyQueue.cs` | BFS |
| Öncelik kuyruğu | `DataStructures/MinHeap.cs` | Dijkstra |
| CSV | `Services/CsvLoader.cs`, `PlaceStore.cs`, `AreaStore.cs` | Durak, bağlantı, yer ve semt verisi |
| JSON | `Services/FavoriteStore.cs`, `SearchHistory.cs` | Favoriler, arama geçmişi |
| Arayüz (bonus) | `Pages/` | Razor Pages web arayüzü |

## Karmaşıklık tablosu

V = durak sayısı, E = bağlantı sayısı, n = eleman sayısı, k = seçilen gezi yeri sayısı, L = ad uzunluğu, P = yazılan önek uzunluğu, M = gezilen düğüm sayısı

| Yapı / algoritma | Zaman | Bellek |
|---|---|---|
| Graph: bağlantı ekleme, komşuları alma | O(1) | O(V + E) |
| MyStack: Push / Pop | O(1) ortalama / O(1) | O(n) |
| MyQueue: Enqueue / Dequeue | O(1) | O(n) |
| MinHeap: Push / Pop / Peek | O(log n) / O(log n) / O(1) | O(n) |
| Trie: ekleme / önek arama | O(L · kelime sayısı) / O(P + M) | O(toplam harf) |
| BFS | O(V + E) | O(V) |
| Dijkstra (durum = durak + hat) | O(E log E) | O(E) |
| Merge sort | O(n log n), kararlı | O(n) |
| Quick sort | Ortalama O(n log n), en kötü O(n²) | O(log n) |
| Binary search (`StopIndex.Resolve`) | O(log n) | O(1) |
| RoutePlanner (6 Dijkstra + 1 BFS) | O(E log E) | O(E) |
| Gezi sırası (`BestOrder`, dal ve sınır) | O(k! · k), k ≤ 5 | O(k) |
| Geri al / yinele | O(1) | O(n) |
| CSV yükleme | O(V + E) | O(V + E) |Z
