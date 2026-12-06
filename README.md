# CreateMyRoute: İstanbul Toplu Taşıma Rota Planlayıcı

İstanbul'da iki nokta arasında toplu taşıma rotası bulan web uygulaması. Rota hesaplamak için hazır bir servis kullanılmıyor; graf, BFS, Dijkstra, Trie, sıralama ve arama algoritmaları projede elle yazıldı. Kapalı hatlar ve trafik yoğunluğu resmî kaynaklardan canlı olarak alınıp rotalara yansıtılıyor.

- **Teknoloji:** ASP.NET Core Razor Pages, .NET 10, C#
- **Veri:** 791 durak, 1218 bağlantı (metro, Marmaray, metrobüs, tramvay, vapur, otobüs, minibüs, dolmuş, füniküler, teleferik, yürüme), 100 gezi yeri, 34 semt

## Nasıl çalıştırılır?

1. `CreateMyRoute.slnx` dosyasını Visual Studio ile aç.
2. **F5**'e bas. Tarayıcıda ana sayfa açılır.
3. Konsolda `Graf yüklendi: 791 durak, 1218 bağlantı` yazısı görünür.

**Yapay zekâ (isteğe bağlı):** Listede olmayan bir yer yazılınca en yakın durağı Gemini'ye sorar. Anahtar koda yazılmaz; **User Secrets**'ta `Gemini:ApiKey1` adıyla durur (projeye sağ tık → *Manage User Secrets*). Anahtar yoksa uygulama yapay zekâ olmadan çalışır.

**Durak / bağlantı verisini yeniden üretmek:** Hatlar `tools/CreateMyRoute.DataGen/IstanbulLines.cs` dosyasında. Yeni hat ekledikten sonra depo kökünde `dotnet run --project tools/CreateMyRoute.DataGen` çalıştırılır; program bütün durakların birbirine bağlı olduğunu kontrol edip `CreateMyRoute/Data/duraklar.csv` ve `baglantilar.csv` dosyalarını yeniden yazar. Projenin tamamı C#; başka dil yok.

**Canlı veri:** İnternet bağlantısı gerekir; anahtar gerekmez. Kaynaklara ulaşılamazsa uygulama canlı bilgi olmadan çalışmaya devam eder.

## Özellikler

- **Rota kartları:** Aynı yolculuk için farklı stratejilerle rotalar bulunur, her ölçütün en iyisi ayrı kartta gösterilir.
- **7 sıralama ölçütü:** En kısa süre, en az aktarma, en az durak, en az ulaşım aracı türü, en az yürüme, trafiksiz (en çok raylı sistem), manzaralı (en çok vapur).
- **Alternatif rotalar:** Gösterilen rotaların hatları cezalandırılıp Dijkstra tekrar çalıştırılır; farklı hatlardan giden 2 rota daha önerilir.
- **Kapalı yollar (canlı):** Metro İstanbul'un sefer durumlarındaki kapalı hat ve istasyonlar ile Şehir Hatları'nın bugünkü duyurularındaki iptal edilen vapur hatları rotalarda kullanılmaz (saatli iptalde hat, duyuruda listelenen ilk ve son sefer saati arasında kapalıdır). Kapalı istasyonda araç durmadan geçer. İETT'nin bugünkü duyuruları her aramada okunur: çalışmayan otobüs / metrobüs hatları, kapalı hat parçaları ("Zincirlikuyu – Söğütlüçeşme arasında hizmet veremeyecek") ve uğranmayan duraklar, duyurudaki saatler içinde rotalarda kullanılmaz. Bitiş tarihi verilmeyen geçici değişiklikler, İETT "eski güzergâhına dönmüştür" diye duyurana kadar geçerli sayılır.
- **Canlı yoğunluk puanı:** İBB'nin 5 dakikada bir güncellenen trafik indeksi gösterilir (🟢 akıcı, 🟡 normal, 🟠 yoğun, 🔴 çok yoğun); otobüs, minibüs ve dolmuş süreleri trafiğe göre uzar.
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
| `Services/` | CSV/JSON okuma-yazma, rota ve gezi planlama, arama geçmişi, yapay zekâ, canlı veri (`MetroStatusService`, `FerryStatusService`, `IettStatusService`, `TrafficService`) |
| `Models/` | `Connection`, `RouteResult`, `RouteLeg`, `RouteQuery`, `Place`... |
| `Pages/` | `Index` (arama formu), `Result` (rota kartları) |
| `Data/` | `duraklar.csv`, `baglantilar.csv`, `yerler.csv`, `semtler.csv` |
| `tools/CreateMyRoute.DataGen/` | Durak ve bağlantı CSV'lerini üreten program (hat listeleri `IstanbulLines.cs`'te) |
| `CreateMyRoute.Tests/` | Birim testleri (xUnit, 122 test) |
| `CreateMyRoute.Benchmarks/` | Performans ölçüm programı |

Her dosyanın başında o dosyada hangi kodların olduğunu anlatan bir "İçindekiler" açıklaması var.

## Veri kaynakları

| Kaynak | Ne için | Nasıl |
|---|---|---|
| [İBB Açık Veri: Minibüs Hatları](https://data.ibb.gov.tr) | Minibüs güzergâhları | `IstanbulLines.cs`'e eklendi, `CreateMyRoute.DataGen` ile CSV'ye yazıldı |
| [Metro İstanbul: Sefer Durumları](https://www.metro.istanbul) | Kapalı hat ve istasyonlar | Her aramada, 10 dk önbellek |
| [Şehir Hatları: Duyurular](https://sehirhatlari.istanbul/tr/duyurular) | İptal edilen vapur hatları ve saatleri | Her aramada, 1 dk önbellek |
| [İETT: Duyurular](https://iett.istanbul/announcement/Index) | Çalışmayan otobüs / metrobüs hatları, kapalı hat parçaları, uğranmayan duraklar | Her aramada, 1 dk önbellek; tüm liste bir kez, sonra sadece yeni duyurular indirilir |
| [İBB Trafik İndeksi](https://data.ibb.gov.tr/dataset/trafik-indeks-degeri-web-servisi) | Canlı yoğunluk puanı | Her aramada, 5 dk önbellek |

Trafik indeksi gerçek veridir. Süreye etkisi bizim modelimizdir: indeks 30'a kadar trafik akıcı sayılır, 30'un üstündeki her puan karayolu süresini %1 uzatır (indeks 70 → 1,4 kat).

## Ödev gereksinimleri nerede?

| Gereksinim | Dosya | Nerede kullanılıyor |
|---|---|---|
| Graf | `DataStructures/Graph.cs` | Duraklar düğüm, hatlar kenar (komşuluk listesi) |
| Trie | `DataStructures/Trie.cs` | Yazarken durak önerisi |
| BFS | `Algorithms/Bfs.cs` | En az duraklı rota (BFS), en az aktarmalı rota (0-1 BFS) |
| Dijkstra | `Algorithms/Dijkstra.cs` | En hızlı rota (aktarma cezalı), alternatif rotalar, gezi süreleri |
| Çok kriterli rota | `Services/RoutePlanner.cs` | Farklı stratejilerin adayları 7 ölçüte göre sıralanır |
| Kapalı yollar (dinamik kenar kaldırma) | `DataStructures/Graph.cs` (`RemoveLine`, `CloseStop`, `RemoveLineSegment`, `CloseLineAt`) | Metro İstanbul, Şehir Hatları ve İETT verisiyle |
| Canlı yoğunluk puanı | `Services/TrafficService.cs`, `Graph.WithTraffic` | İBB trafik indeksi |
| Merge sort | `Algorithms/Sorting.cs` | Rotaları ölçüte göre sıralamak (kararlı olduğu için) |
| Quick sort | `Algorithms/Sorting.cs` | Durak adlarını alfabetik sıralamak |
| Binary search | `Algorithms/Searching.cs` | Yazılan adı gerçek durak adına çevirmek (`StopIndex`) |
| Stack | `DataStructures/MyStack.cs` | Rotayı sondan başa toplayıp düzeltmek (`PathBuilder`), geri al / yinele (`SearchHistory`) |
| Queue | `DataStructures/MyQueue.cs` | BFS ve 0-1 BFS (iki kuyruk: bu tur / sonraki tur) |
| Öncelik kuyruğu | `DataStructures/MinHeap.cs` | Dijkstra |
| CSV | `Services/CsvLoader.cs`, `PlaceStore.cs`, `AreaStore.cs` | Durak, bağlantı, yer ve semt verisi |
| JSON | `Services/FavoriteStore.cs`, `SearchHistory.cs`, canlı veri servisleri | Favoriler, arama geçmişi, Metro İstanbul ve trafik cevapları |
| Arayüz (bonus) | `Pages/` | Razor Pages web arayüzü |

## Karmaşıklık tablosu

**Kısaltmalar:**

| Harf | Anlamı | Bu projede |
|---|---|---|
| V | Durak sayısı | 791 |
| E | Bağlantı sayısı (her biri iki yönde saklanır) | 1218 |
| S | Dijkstra / 0-1 BFS durum sayısı: (durak, binilen hat) çiftleri | 2328 |
| T | Durumlar arası geçiş sayısı | 11.099 |
| n | Yapıdaki eleman sayısı | |
| L, w | Adın harf ve kelime sayısı | |
| P, M | Yazılan ön ekin uzunluğu, önek altında gezilen düğüm sayısı | |
| d, D | Kapanan durağın bağlantı sayısı, komşularının en büyük bağlantı sayısı | d ≤ 22 |
| k | Seçilen gezi yeri sayısı | ≤ 5 |

"Amortize O(1)": dizi dolunca 2 katına büyür, o işlem O(n) sürer; ama bu seyrek olduğu için ortalaması O(1)'dir.

### Veri yapıları: işlem işlem

| Yapı | İşlem | Metot | Zaman | Ek bellek |
|---|---|---|---|---|
| **MyStack** (dizi) | push | `Push` | O(1) amortize | O(1) |
| | pop | `Pop` | O(1) | O(1) |
| | peek | `Peek` | O(1) | O(1) |
| | arama | yok (gerekmedi; yapılsaydı O(n)) | | |
| | temizleme | `Clear` | O(n) | O(1) |
| | kopyalama | `ToArray` | O(n) | O(n) |
| **MyQueue** (bağlı liste) | enqueue | `Enqueue` | O(1) | O(1) (yeni düğüm) |
| | dequeue | `Dequeue` | O(1) | O(1) |
| | peek | `Peek` | O(1) | O(1) |
| | arama | yok (gerekmedi; yapılsaydı O(n)) | | |
| **MinHeap** (dizi, ikili yığın) | ekleme | `Push` | O(log n), dolunca büyüme amortize | O(1) |
| | en küçüğü silme | `Pop` | O(log n) | O(1) |
| | en küçüğe bakma | `Peek` | O(1) | O(1) |
| | herhangi bir elemanı arama / silme | yok: Dijkstra eski kaydı silmez, çıkınca `done` ile atlar (tembel silme) | yapılsaydı O(n) | |
| **Trie** | ekleme | `Insert` | O(L · w): her kelime başından bir anahtar | O(L · w) düğüm |
| | arama | `Contains` | O(L + o düğümdeki ad sayısı) | O(L) |
| | önek arama | `StartsWith` | O(P + M) | O(sonuç sayısı) |
| | silme | yok: duraklar açılışta bir kez eklenir | | |
| **Graph** (komşuluk listesi) | durak ekleme | `AddStop` | O(1) | O(1) |
| | bağlantı ekleme | `AddConnection` | O(1) amortize (iki yön) | O(1) |
| | arama | `HasStop`, `GetNeighbors` | O(1) | O(1) |
| | hat silme | `RemoveLine` | O(V + E) | O(1) |
| | durak kapatma | `CloseStop` | O(d · (d + D)) | O(d²) yeni bağlantı |
| | kopyalama | `Clone` | O(V + E) | O(V + E) |
| | kapanış uygulama | `WithClosures` | O(V + E) + kapanışlar | O(V + E) |
| | trafik uygulama | `WithTraffic` | O(V + E) | O(V + E) |
| | hat listesi | `GetLines` | O(E) | O(E) |
| **StopIndex** (sıralı liste) | kurma | kurucu (`QuickSort`) | O(n log n), açılışta bir kez | O(n) |
| | arama | `Resolve` (`BinarySearch`) | O(log n) | O(1) |
| | ekleme / silme | yok (sıralı listede O(n) olurdu) | | |
| **SearchHistory** (iki MyStack) | yeni arama | `Visit` | O(1) + ileri yığınını temizleme O(n) | O(1) |
| | geri al / yinele | `Undo` / `Redo` | O(1) | O(1) |
| **FavoriteStore** (JSON dosyası) | ekleme / silme / listeleme | `Add` / `Remove` / `GetAll` | O(f): dosya okunup yazılır (f = favori sayısı) | O(f) |

### Algoritmalar

| Algoritma | Metot | Zaman | Bellek |
|---|---|---|---|
| BFS: en az durak | `Bfs.FindFewestStops` | O(V + E) | O(V) |
| 0-1 BFS: en az aktarma | `Bfs.FindFewestTransfers` | O(S + T) | O(S) |
| Dijkstra: en hızlı rota | `Dijkstra.FindFastest` | O(T log T) | O(T) |
| Dijkstra: bir duraktan bütün duraklara | `Dijkstra.AllTimesFrom` | O(T log T) | O(T) |
| Yolu toparlama | `PathBuilder.Build` | O(p), p = rotadaki bağlantı sayısı | O(p) |
| Merge sort | `Sorting.MergeSort` | O(n log n), kararlı | O(n) |
| Quick sort | `Sorting.QuickSort` | Ortalama O(n log n), en kötü O(n²) | O(log n) |
| Binary search | `Searching.BinarySearch` | O(log n) | O(1) |
| Gezi sırası (dal ve sınır) | `BestOrder.Find` | En kötü O(k! · k), k ≤ 5 | O(k) |
| Rota seçenekleri | `RoutePlanner.Plan` | 6 Dijkstra + 2 BFS + en fazla 4 Dijkstra (alternatif) → O(T log T) | O(T) |
| Gezi yeri önerisi | `TourPlanner.FindCandidates` | 2 × `AllTimesFrom` + sıralama → O(T log T) | O(T) |
| Hat parçası kapatma | `Graph.RemoveLineSegment` | O(V + E) (hat üzerinde BFS) | O(V) |
| Hattın bir durağa uğramaması | `Graph.CloseLineAt` | O(d), d = durağın bağlantı sayısı | O(d) |
| CSV yükleme | `CsvLoader.LoadGraph` | O(V + E) | O(V + E) |
| Canlı veri okuma | `MetroStatusService`, `FerryStatusService`, `IettStatusService`, `TrafficService` | O(cevap boyutu); önbellekteyken O(1) | O(cevap boyutu) |

## İteratif mi, rekürsif mi?

| Algoritma | Metot | Yöntem | Neden | Çağrı yığını derinliği |
|---|---|---|---|---|
| BFS, 0-1 BFS | `Bfs.*` | İteratif | Kuyruk (`MyQueue`) zaten "sıradaki"yi tutar; rekürsiyon gerekmez | O(1) |
| Dijkstra | `Dijkstra.*` | İteratif | Öncelik kuyruğu (`MinHeap`) her adımda en yakını verir; döngüyle doğal yazılır | O(1) |
| Yolu toparlama | `PathBuilder.Build` | İteratif | Varıştan geriye gidip yığına (`MyStack`) koyar; rekürsif yazılsaydı derinlik rota uzunluğu kadar olurdu | O(1) |
| Merge sort | `Sorting.MergeSort` | Rekürsif (birleştirme adımı iteratif) | Böl ve yönet: listeyi ikiye bölüp her yarıyı aynı yöntemle sıralamak en doğal yazım | O(log n) |
| Quick sort | `Sorting.QuickSort` | Karma: küçük parça rekürsif, büyük parça döngü | Hep rekürsif olsaydı en kötü durumda derinlik O(n) olurdu; böylece en kötü durumda bile O(log n) | O(log n) |
| Binary search | `Searching.BinarySearch` | İteratif | Rekürsif yazılsaydı O(log n) yığın kullanırdı; döngüyle O(1) bellek | O(1) |
| Trie ekleme / arama | `Trie.InsertKey`, `Trie.Find` | İteratif | Harf harf aşağı inmek düz bir döngü | O(1) |
| Trie önek toplama | `Trie.Collect` | Rekürsif (derinlik öncelikli) | Alt ağacın her dalını gezmek rekürsif olarak en kısa yazılır | O(en uzun ad) |
| Gezi sırası | `BestOrder.Find` | Rekürsif (geri izleme) | Her adımda bir yer seçip kalanlar için aynı soruyu sormak; seçim geri alınıp diğeri denenir | O(k), k ≤ 5 |
| MinHeap yukarı / aşağı taşıma | `SiftUp`, `SiftDown` | İteratif | Her adımda tek bir ebeveyn ya da çocuğa gidilir; döngü yeterli | O(1) |
| Graf işlemleri | `Graph.*` | İteratif | Listeler üzerinde düz döngüler | O(1) |

## Birim testleri

`CreateMyRoute.Tests` projesinde **122 test** var, hepsi geçiyor. Visual Studio'da *Test → Test Gezgini → Tümünü Çalıştır* ya da komut satırında:

```
dotnet test CreateMyRoute.Tests
```

İnternet gerekmez; canlı veri servisleri örnek cevaplarla denenir.

| Dosya | Ne test ediliyor |
|---|---|
| `DataStructureTests.cs` | MyStack (LIFO, büyüme, boş yığın hatası), MyQueue (FIFO), MinHeap (rastgele 10.000 sayıda hep en küçüğü verir), Trie (önek, Türkçe karakter / büyük harf farkı, kelime başından arama) |
| `SortingSearchingTests.cs` | Merge sort ve quick sort: rastgele, sıralı, ters sıralı, hepsi eşit, boş, tek elemanlı girdide .NET'in sıralamasıyla aynı sonuç; merge sort kararlılığı; binary search (var olan / olmayan / boş liste) |
| `GraphTests.cs` | Bağlantının iki yönlü eklenmesi, hat silme, durak kapatma (araç durmadan geçer, yürüme kalır), kapanışların asıl grafı bozmaması, trafikte otobüsün uzayıp rotanın raylıya geçmesi |
| `RoutingTests.cs` | Elle kurulmuş küçük graflarda BFS, 0-1 BFS (yürüme aktarma sayılmaz), Dijkstra (aktarma cezası, `allow`, `cost`); `BestOrder`'ın bütün sıraları tek tek deneyen yöntemle aynı sonucu vermesi; gerçek veride 300 rastgele yolculukta algoritmaların birbirini doğrulaması; `RoutePlanner` kartlarının geçerli ve birbirinden farklı olması |
| `ServiceTests.cs` | Geri al / yinele ve JSON'a yazıp okuma; yazılan adı durağa çevirme; Metro İstanbul cevabından kapalı hat / istasyon okuma; Şehir Hatları duyurusunun bugüne ait olup olmadığı, hangi hatları kapattığı ve saatli iptalde hangi saatlerde kapalı olduğu; trafik indeksinden puan ve katsayı |
| `IettStatusTests.cs` | Hattın sadece bir parçasını kapatma (diğer hatlar ve asıl graf bozulmaz); gerçek İETT duyuru metinlerinden (maraton, tören, yarış) kapanan metrobüs parçası, güzergâh dışı kalan duraklar, çalışmayan hatlar; tarihlerin hat kodu sanılmaması; saat aralığı; bitişi duyurulmamış geçici değişikliğin sürmesi, dönüş duyurusuyla bitmesi; sitenin HTML'ini okuma |

**Testlerin yakaladığı hata:** Arama geçmişi bozuk bir metinle okunursa sonuç sayfası çöküyordu (`SearchHistory.FromJson`). Artık boş geçmişle devam ediyor.

**Gerçek veride çapraz kontrol:** 300 rastgele yolculukta şu kurallar sınanıyor: Dijkstra'nın rotasından daha kısa tahmini süreli rota yok; BFS'in rotasından daha az duraklı rota yok; 0-1 BFS'in bulduğu aktarma sayısı, aktarma cezası çok büyük Dijkstra'nınkiyle aynı; bütün rotalar kopuksuz ve graftaki gerçek bağlantılardan oluşuyor.

## Performans ölçümleri

`CreateMyRoute.Benchmarks` programıyla ölçüldü:

```
dotnet run -c Release --project CreateMyRoute.Benchmarks
```

Her ölçüm önce ısınma için çalıştırılır, kısa işlemler en az 50 ms sürene kadar tekrarlanır, her ölçümden önce bellek temizlenir ve 7 ölçümün ortancası alınır. Ölçüm makinesi: 22 çekirdekli dizüstü bilgisayar, .NET 10, Release. Süreler makineye göre değişir; önemli olan **büyüme oranı**: n 10 katına çıkınca süre kaç katına çıkıyor, teori ne diyor.

### Sıralama (rastgele tamsayılar)

| n | Merge sort | Quick sort | Ölçülen büyüme (merge / quick) | Teorinin beklediği (n log n) |
|---|---|---|---|---|
| 1.000 | 227 µs | 94 µs | - | - |
| 10.000 | 2,6 ms | 1,7 ms | ×11,3 / ×17,6 | ×13,3 |
| 100.000 | 33,3 ms | 14,1 ms | ×13,0 / ×8,5 | ×12,5 |
| 1.000.000 | 359,5 ms | 218,6 ms | ×10,8 / ×15,5 | ×12,0 |

Merge sort teoriye çok yakın büyüyor. Quick sort'un büyümesi adımdan adıma oynuyor (×8,5 – ×17,6) ama ortalaması (×13,9) yine n log n'e yakın; oynamanın sebebi listenin işlemci önbelleğine sığıp sığmaması. Quick sort her boyutta merge sort'tan hızlı: yerinde sıraladığı için yeni liste oluşturmuyor.

### Binary search (arama başına)

| n | Arama başına | Karşılaştırma sayısı (log₂ n) |
|---|---|---|
| 1.000 | 103 ns | ~10 |
| 10.000 | 120 ns | ~14 |
| 100.000 | 171 ns | ~17 |
| 1.000.000 | 293 ns | ~20 |

Liste 1000 kat büyüdü, arama süresi 3 kattan az arttı: O(log n). Son satırdaki sıçrama, 1 milyonluk listenin işlemci önbelleğine sığmamasından.

### MyStack, MyQueue, MinHeap (n eleman ekle + hepsini çıkar, işlem başına)

| n | MyStack Push+Pop | MyQueue Enqueue+Dequeue | MinHeap Push+Pop |
|---|---|---|---|
| 1.000 | 6 ns | 13 ns | 103 ns |
| 10.000 | 7 ns | 14 ns | 182 ns |
| 100.000 | 6 ns | 20 ns | 177 ns |
| 1.000.000 | 5 ns | 55 ns | 301 ns |

- **MyStack:** İşlem başına süre n'den bağımsız: O(1). Dizi büyütmeleri seyrek olduğu için fark edilmiyor (amortize O(1)).
- **MyQueue:** 100.000'e kadar sabit. 1 milyonda yavaşlıyor: bağlı listede her eleman ayrı bir düğüm, bellekte dağınık duruyor ve bellek temizliği (GC) daha çok çalışıyor. İşlem sayısı yine O(1); yavaşlık donanımdan.
- **MinHeap:** Yavaşça artıyor (103 → 301 ns), O(log n) ile uyumlu. Yığın ve kuyruktan 10-50 kat yavaş: her işlemde log n kadar yer değiştirme var.

### Gerçek İstanbul grafı (791 durak, 1218 bağlantı, rastgele yolculuk ortalaması)

| İşlem | Ortalama süre |
|---|---|
| Trie önek arama (`StartsWith`, 8 öneri) | 1 µs |
| BFS en az durak (`FindFewestStops`) | 149 µs |
| 0-1 BFS en az aktarma (`FindFewestTransfers`) | 534 µs |
| Dijkstra en hızlı (`FindFastest`) | 897 µs |
| Dijkstra bütün duraklara (`AllTimesFrom`) | 1,8 ms |
| Bütün rota kartları (`RoutePlanner.Plan`, alternatifler dahil) | 8,6 ms |
| Graf kopyası (`Clone`) | 101 µs |
| Kapanış uygulama (`WithClosures`: M2 + 1 istasyon) | 130 µs |
| Trafik uygulama (`WithTraffic`, ×1,4) | 237 µs |

- BFS, 0-1 BFS ve Dijkstra'nın sıralaması teoriyle aynı: BFS O(V + E) durakların üzerinden geçer; 0-1 BFS ve Dijkstra (durak, hat) durumlarının üzerinden geçer (S = 2328 durum, T = 11.099 geçiş); Dijkstra ayrıca öncelik kuyruğu yüzünden log T kadar daha yavaş.
- Bir aramanın bütün kartları (6 Dijkstra + 2 BFS + en fazla 4 alternatif) 10 ms'nin altında: kullanıcı beklemiyor.
- Kapanış ve trafik için grafın kopyalanması (O(V + E)) 0,1-0,2 ms: her aramada kopya almak sorun değil.

### Dijkstra büyüme (ızgara şeklinde yapay graflar)

Gerçek graf tek boyutta olduğu için büyümeyi görmek için yapay graflar kuruldu: her satır bir metro hattı, her sütun bir otobüs hattı.

| Durak (V) | Bağlantı (E) | Süre | Ölçülen büyüme | Teorinin beklediği (E log E) |
|---|---|---|---|---|
| 625 | 1.200 | 1,0 ms | - | - |
| 2.500 | 4.900 | 5,7 ms | ×5,5 | ×4,9 |
| 10.000 | 19.800 | 26,1 ms | ×4,6 | ×4,7 |
| 40.000 | 79.600 | 124,1 ms | ×4,8 | ×4,6 |

Ölçülen büyüme teorinin beklediğiyle neredeyse aynı: Dijkstra O(E log E) davranıyor.
