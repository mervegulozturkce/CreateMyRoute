// ============================================================
// RailNetworkBuilder.cs — Metro İstanbul'un resmî hatlarını grafa uygular
// İçindekiler:
//   - RailUpdate: uygulanan hatlar, yeni duraklar, konumu bulunamayan istasyonlar, durakların konumları, hatların peron konumları
//   - Apply: eski hat bağlantıları silinir, resmî istasyonlar ve ortalama sürelerle yeniden eklenir
//   - AddTrains: işletme saatleri ve sefer sıklığından trenlerin istasyonlardan geçiş saatleri (durakta bekleme)
//   - Locate: Metro İstanbul'daki istasyon adının İBB verisindeki konumu
//   - OldNames: resmî istasyon adının grafımızdaki (CSV) durak adı, hat içinde bire bir
//   - StopNames: aynı adlı istasyonlar ancak birbirine yakınsa aynı durak olur
//   - Norm, Parts, Related, Levenshtein: ad karşılaştırma yardımcıları
//   - TransferPairs: aynı durakta farklı yerdeki iki hattın peronu (istasyon içi aktarma yürüyüşü sorulacak çiftler)
// ============================================================
// Aktarma, grafta aynı durak adı üzerinden olur (M3 ve M9 "İkitelli Sanayi"). Bu yüzden durak adı önemli:
//   - Ad sadece adla eşleştirilirse uzak istasyonlar birleşir: T3 "Çarşı" (Kadıköy) M5 "Çarşı"ya (Ümraniye) bağlanırdı.
//   - Bu yüzden konum kullanılır: aynı adlı istasyonlar SameStationMeters'tan yakınsa aynı durak, değilse
//     "Çarşı (T3)" gibi hat koduyla ayrılır.
//   - Adı farklı istasyonlar birleştirilmez (Alibeyköy M7 ↔ "Alibeyköy Metro" T5); aralarındaki yürüme
//     bağlantısı ileride OpenStreetMap yürüme süreleriyle eklenecek.
// Eski verimizdeki ad korunur ki otobüs / vapur / Marmaray aktarmaları kopmasın; ama eski ad Marmaray gibi
// değişmeyen bir hatta da varsa ve İBB'ye göre o istasyon uzaktaysa (M4 "Kartal" ↔ Marmaray "Kartal") ad
// Marmaray'da kalır, M4'ünki "Kartal (M4)" olur.
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Unlocated: konumu İBB verisinde bulunamayan istasyonlar ("M1A Atatürk Havalimanı"); bunlar sadece adla eşleştirilir.
    // Locations: graftaki durak adı → İBB konumu (değişmeyen Marmaray / F2 durakları dahil); otobüs duraklarını bağlamak için
    // Departures: tarife günü → trenlerin istasyonlardan geçiş saatleri (sefer sıklığından; işletmesi yazmayan hat yok)
    // Platforms: (graftaki durak, hat) → o hattın o duraktaki İBB konumu (aktarma istasyonunda her hattın kendi noktası)
    public record RailUpdate(List<MetroLine> Lines, List<string> NewStops, List<string> Unlocated, Dictionary<string, StationPoint> Locations,
                             Dictionary<ServiceDay, Timetable> Departures, Dictionary<(string Stop, string Line), StationPoint>? Platforms = null)
    {
        public static readonly RailUpdate None = new(new(), new(), new(), new(), new());
    }

    public static class RailNetworkBuilder
    {
        // Aynı adlı iki istasyon bu mesafeden (kuş uçuşu, metre) yakınsa aynı durak sayılır.
        // İBB verisinde gerçek aktarma istasyonları 19–279 m (İkitelli Sanayi, Yenikapı, Eminönü), aynı adlı ama
        // ayrı yerler 554 m ve üstü (T1 / M1A Aksaray 554 m, M4 / M8 Bostancı 1.644 m). Bu sınır bizim seçimimizdir.
        public const double SameStationMeters = 400;

        // İki hattın İBB noktası bundan yakınsa aynı peron / bina sayılır, aktarma yürüyüşü sorulmaz (ORS iki noktayı aynı
        // yola oturtur, 1–2 sn çıkar; OrsTime.IsImplausible'daki 10 m sınırıyla aynı)
        public const double MinTransferMeters = 10;
        // ORS'un yürüdüğü yol kuş uçuşunun bu katından uzunsa istasyon içini bilmediği için rayın / yolun etrafından
        // dolaşmış sayılır, süre kullanılmaz (resmî değil, bizim eşiğimiz; ekranda "bilinmiyor" yazar)
        public const double MaxTransferDetour = 3;

        // lines: Metro İstanbul'dan okunan hatlar; points: İBB istasyon konumları (boşsa uygulanmaz, ad tek başına yetmez)
        public static RailUpdate Apply(Graph graph, IReadOnlyList<MetroLine> lines, IReadOnlyList<StationPoint> points)
        {
            if (lines.Count == 0 || points.Count == 0)
                return RailUpdate.None;

            var codes = lines.Select(l => l.Code).ToHashSet();
            var lineStops = StopsByLine(graph);
            var anchors = Anchors(lineStops, codes, points);
            var platforms = new Dictionary<(string Stop, string Line), StationPoint>();
            foreach (var (line, stops) in lineStops.Where(l => !codes.Contains(l.Key)))
                foreach (var stop in stops)
                    if (Platform(points, line, stop) is StationPoint point)
                        platforms.TryAdd((stop, line), point);   // değişmeyen hatlar (Marmaray, F2...)

            var located = new Dictionary<(string Line, string Station), StationPoint>();
            var oldNames = new Dictionary<(string Line, string Station), string>();
            foreach (var line in lines)
            {
                foreach (var (station, point) in Locate(line, points))
                    located[(line.Code, station)] = point;
                var known = line.KnownOldNames ?? new Dictionary<string, string>();
                foreach (var (station, old) in known)
                    oldNames[(line.Code, station)] = old;
                var oldStops = (lineStops.GetValueOrDefault(line.Code) ?? new List<string>()).Except(known.Values);
                foreach (var (station, old) in OldNames(line.Stations.Where(s => !known.ContainsKey(s)).ToList(), oldStops))
                    oldNames[(line.Code, station)] = old;
            }

            var names = StopNames(lines, located, oldNames, anchors);

            foreach (var code in codes)
                graph.RemoveLine(code);
            var newStops = new List<string>();
            var departures = Enum.GetValues<ServiceDay>().ToDictionary(day => day, _ => new Timetable());
            foreach (var line in lines)
            {
                var stops = line.Stations.Select(s => names[(line.Code, s)]).ToList();
                foreach (var stop in stops.Where(s => !graph.HasStop(s)))
                {
                    graph.AddStop(stop);
                    newStops.Add(stop);
                }
                for (int i = 0; i + 1 < stops.Count; i++)
                    graph.AddConnection(new Connection
                    {
                        From = stops[i], To = stops[i + 1], Vehicle = line.Vehicle, Line = line.Code,
                        DurationSec = Connection.Seconds(line.MinutesOf(i))
                    });
                AddTrains(departures, line, stops);
            }

            var unlocated = lines.SelectMany(l => l.Stations.Where(s => !located.ContainsKey((l.Code, s))).Select(s => $"{l.Code} {s}")).ToList();
            var locations = new Dictionary<string, StationPoint>(anchors);
            foreach (var (key, point) in located)
            {
                locations.TryAdd(names[key], point);
                platforms.TryAdd((names[key], key.Line), point);
            }
            return new RailUpdate(lines.ToList(), newStops, unlocated, locations, departures, platforms);
        }

        // Raylıda sefer saatleri yayımlanmıyor. Metro İstanbul'un yazdığı işletme saatleri ve sefer sıklığından:
        // her iki uçtan ilk tren açılışta, sonra her sıklıkta bir tren kalkar, son tren kapanışta ya da hemen öncesinde.
        // Tren bir istasyona kalkış + o istasyona kadarki yol süresinde gelir (yol süresi grafa eklenenle aynı).
        // Kullanıcının kararı (Aralık 2026). Sıklık çoğu hatta pik saat için yazılı: pik dışında bekleme daha uzun olabilir.
        internal static void AddTrains(Dictionary<ServiceDay, Timetable> departures, MetroLine line, List<string> stops)
        {
            if (line.Service is not MetroService service)
                return;
            var forward = Enumerable.Range(0, stops.Count - 1).Select(i => Connection.Seconds(line.MinutesOf(i))).ToList();
            foreach (var (day, (open, close)) in service.Hours)
                foreach (bool reverse in new[] { false, true })
                {
                    var order = reverse ? Enumerable.Reverse(stops).ToList() : stops;
                    var times = reverse ? Enumerable.Reverse(forward).ToList() : forward;
                    for (int start = open; start <= close; start += service.HeadwaySec)
                    {
                        int at = start;
                        for (int i = 0; i + 1 < order.Count; i++)
                        {
                            departures[day].Add(line.Code, order[i], order[i + 1], at);
                            at += times[i];
                        }
                    }
                }
        }

        // Metro İstanbul'daki istasyon adlarının İBB konumları. Sırayla (her İBB noktası bir kez kullanılır):
        //   1. Aynı hatta aynı ad ("Kozyatağı")
        //   2. Aynı hatta yakın ad, tek aday varsa: "Sanayi Mahallesi" ↔ "Sanayi Mah.", "Sabiha Gökçen Havalimanı" ↔
        //      "Sabiha Gökçen", "Piyer Loti" ↔ "Pier Loti" (bir harf farkı)
        //   3. Başka hatta aynı ad, adaylar aynı yerdeyse: M1B'nin "Aksaray"ı İBB'de M1A'da kayıtlı
        //      (T1 "Aksaray" 554 m ötede olduğu için M1B Aksaray'a konum verilmez, sadece adla eşleşir)
        internal static Dictionary<string, StationPoint> Locate(MetroLine line, IReadOnlyList<StationPoint> points)
        {
            var pool = points.Where(p => p.Line == line.Code).ToList();
            var result = new Dictionary<string, StationPoint>();

            foreach (var station in line.Stations.Distinct())
                if (pool.FirstOrDefault(p => Norm(p.Name) == Norm(station)) is StationPoint same)
                {
                    result[station] = same;
                    pool.Remove(same);
                }

            foreach (var station in line.Stations.Distinct().Where(s => !result.ContainsKey(s)))
            {
                var near = pool.Where(p => Related(station, p.Name)).ToList();
                if (near.Count == 1)
                {
                    result[station] = near[0];
                    pool.Remove(near[0]);
                }
            }

            foreach (var station in line.Stations.Distinct().Where(s => !result.ContainsKey(s)))
            {
                var elsewhere = points.Where(p => Norm(p.Name) == Norm(station)).ToList();
                if (elsewhere.Count > 0 && elsewhere.All(p => p.MetersTo(elsewhere[0]) <= SameStationMeters))
                    result[station] = elsewhere[0];
            }
            return result;
        }

        // Resmî istasyon adı → aynı hattın eski verimizdeki durak adı. Bire bir: bir eski durak tek istasyona verilir,
        // birden fazla aday varsa hiçbiri verilmez ("Alibeyköy Merkez" / "Alibeyköy Metro" ↔ eski "Alibeyköy"). Sırayla:
        //   1. Aynı ad   2. Adın bir parçası: "Topkapı-Ulubatlı" → "Topkapı"   3. Parçaları aynı: "Giyimkent-Tekstilkent"
        //   4. Biri ötekinin başı: "Bahariye" → "Bahariye Caddesi"
        internal static Dictionary<string, string> OldNames(IReadOnlyList<string> stations, IEnumerable<string> oldStops)
        {
            var free = oldStops.ToHashSet();
            var result = new Dictionary<string, string>();
            var rules = new Func<string, string, bool>[]
            {
                (s, old) => Norm(s) == Norm(old),
                (s, old) => Parts(s).Count > 1 && Parts(s).Contains(Norm(old)),
                (s, old) => Parts(s).SetEquals(Parts(old)),
                (s, old) => IsPrefix(Norm(s), Norm(old), 4)
            };
            foreach (var rule in rules)
            {
                var candidates = stations.Distinct().Where(s => !result.ContainsKey(s))
                    .Select(s => (Station: s, Olds: free.Where(old => rule(s, old)).ToList()))
                    .ToList();
                foreach (var (station, olds) in candidates)
                    if (olds.Count == 1 && free.Contains(olds[0]) && candidates.Count(c => c.Olds.Contains(olds[0])) == 1)
                    {
                        result[station] = olds[0];
                        free.Remove(olds[0]);
                    }
            }
            return result;
        }

        // Her istasyonun graftaki durak adı.
        //   1. Eski verimizdeki adı varsa o; yoksa başka hatta aynı adlı ve yakın bir istasyonun adı
        //      (F4 "Boğaziçi Ü./Hisarüstü" = M6 "Boğaziçi Ü.-Hisarüstü"); o da yoksa resmî adı.
        //   2. Aynı adı alan istasyonlar konuma göre gruplanır (birbirine SameStationMeters'tan yakın olanlar bir grup).
        //      Adı korunan grup: değişmeyen bir hattaki (Marmaray) aynı adlı durağa yakın olan; öyle bir durak yoksa en
        //      kalabalık grup. Diğer gruplar "Ad (hat kodları)" olur. Konumu bilinmeyen istasyon adını korur.
        internal static Dictionary<(string Line, string Station), string> StopNames(
            IReadOnlyList<MetroLine> lines,
            IReadOnlyDictionary<(string Line, string Station), StationPoint> located,
            IReadOnlyDictionary<(string Line, string Station), string> oldNames,
            IReadOnlyDictionary<string, StationPoint> anchors)
        {
            var stations = lines.SelectMany(l => l.Stations.Distinct().Select(s => (Line: l.Code, Station: s))).ToList();
            var name = new Dictionary<(string Line, string Station), string>();
            foreach (var key in stations)
                if (oldNames.TryGetValue(key, out var old))
                    name[key] = old;

            foreach (var key in stations.Where(k => !name.ContainsKey(k)))
            {
                var twin = located.TryGetValue(key, out var here)
                    ? stations.FirstOrDefault(o => o.Line != key.Line && name.ContainsKey(o) && Norm(o.Station) == Norm(key.Station)
                                                   && located.TryGetValue(o, out var there) && there.MetersTo(here) <= SameStationMeters)
                    : default;
                name[key] = twin.Line != null ? name[twin] : key.Station;
            }

            var result = new Dictionary<(string Line, string Station), string>(name);
            foreach (var group in stations.GroupBy(k => name[k]))
            {
                var places = new List<List<(string Line, string Station)>>();
                foreach (var key in group.Where(located.ContainsKey))
                {
                    var place = places.FirstOrDefault(p => p.Any(o => located[o].MetersTo(located[key]) <= SameStationMeters));
                    if (place != null)
                        place.Add(key);
                    else
                        places.Add(new List<(string Line, string Station)> { key });
                }

                var keeper = anchors.TryGetValue(group.Key, out var anchor)
                    ? places.FirstOrDefault(p => p.Any(o => located[o].MetersTo(anchor) <= SameStationMeters))
                    : places.OrderByDescending(p => p.Count).FirstOrDefault();
                foreach (var place in places.Where(p => p != keeper))
                {
                    string suffix = string.Join(", ", place.Select(o => o.Line).Distinct().Order());
                    foreach (var key in place)
                        result[key] = $"{group.Key} ({suffix})";
                }
            }
            return result;
        }

        // Hat → o hattın graftaki durakları
        private static Dictionary<string, List<string>> StopsByLine(Graph graph) =>
            graph.Stops.SelectMany(s => graph.GetNeighbors(s).Where(c => c.Line != "").Select(c => (c.Line, Stop: s)))
                .Distinct()
                .GroupBy(x => x.Line)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Stop).ToList());

        // Değişmeyen raylı hatların (Marmaray, M11, F2...) duraklarının İBB konumları (aynı hatta aynı ad; adımızdaki
        // ayırt edici parantez yok sayılır: "Fatih (Gebze)" ↔ İBB "Fatih"). Değişen hattaki aynı adlı istasyon bunlara uzaksa adı alamaz.
        private static Dictionary<string, StationPoint> Anchors(Dictionary<string, List<string>> lineStops, HashSet<string> replaced,
                                                                IReadOnlyList<StationPoint> points)
        {
            var anchors = new Dictionary<string, StationPoint>();
            foreach (var (line, stops) in lineStops.Where(l => !replaced.Contains(l.Key)))
                foreach (var stop in stops)
                    if (Platform(points, line, stop) is StationPoint point)
                        anchors.TryAdd(stop, point);
            return anchors;
        }

        // Aynı durakta, birbirinden ayrı yerde kayıtlı (MinTransferMeters'tan uzak) iki raylı hattın peronu; iki yön.
        // İstasyon içi aktarma yürüyüşü bu çiftler için OpenRouteService'e sorulur.
        public static List<(string Stop, string FromLine, string ToLine, StationPoint From, StationPoint To)> TransferPairs(
            IReadOnlyDictionary<(string Stop, string Line), StationPoint> platforms)
        {
            var pairs = new List<(string, string, string, StationPoint, StationPoint)>();
            foreach (var stop in platforms.GroupBy(p => p.Key.Stop).Where(g => g.Count() > 1))
                foreach (var a in stop)
                    foreach (var b in stop)
                        if (a.Key.Line != b.Key.Line && a.Value.MetersTo(b.Value) > MinTransferMeters)
                            pairs.Add((stop.Key, a.Key.Line, b.Key.Line, a.Value with { Name = stop.Key }, b.Value with { Name = stop.Key }));
            return pairs;
        }

        // Değişmeyen bir hattın (Marmaray) durağının İBB konumu: aynı hatta aynı ad (adımızdaki parantez yok sayılır)
        private static StationPoint? Platform(IReadOnlyList<StationPoint> points, string line, string stop) =>
            points.FirstOrDefault(p => p.Line == line && Norm(p.Name) == Norm(stop))
            ?? points.FirstOrDefault(p => p.Line == line && Norm(p.Name) == Norm(WithoutParenthesis(stop)));

        // "Fatih (Gebze)" → "Fatih"
        private static string WithoutParenthesis(string name) =>
            System.Text.RegularExpressions.Regex.Replace(name, @"\s*\([^)]*\)\s*$", "");

        // Yakın ad: kısaltma / ek farkı ("Sanayi Mah." ↔ "Sanayi Mahallesi", "Kadıköy İDO" ↔ "İDO") ya da tek harf farkı
        internal static bool Related(string a, string b) =>
            IsPrefix(Norm(a), Norm(b), 3) || IsSuffix(Norm(a), Norm(b), 3) ||
            Parts(a).Any(pa => Parts(b).Any(pb => IsPrefix(pa, pb, 4) || IsSuffix(pa, pb, 4))) ||
            Levenshtein(Norm(a), Norm(b)) <= 1;

        // Karşılaştırma anahtarı: kısaltmalar açılır, Türkçe harf / büyük harf / noktalama farkı silinir
        // ("Sanayi Mah." → "sanayimahallesi", "Boğaziçi Ü.-Hisarüstü" → "bogaziciuhisarustu")
        internal static string Norm(string s)
        {
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\bMah\.|\bMh\.", "Mahallesi");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\bSk\.", "Sokak");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\bCd\.", "Caddesi");
            return new(Trie.Normalize(s).Where(char.IsLetterOrDigit).ToArray());
        }

        // "Topkapı-Ulubatlı" → { "topkapi", "ulubatli" }
        private static HashSet<string> Parts(string s) =>
            s.Split(new[] { '-', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .Select(Norm).Where(p => p != "").ToHashSet();

        private static bool IsPrefix(string a, string b, int min) =>
            Math.Min(a.Length, b.Length) >= min && (a.StartsWith(b) || b.StartsWith(a));

        private static bool IsSuffix(string a, string b, int min) =>
            Math.Min(a.Length, b.Length) >= min && (a.EndsWith(b) || b.EndsWith(a));

        // İki ad arasındaki harf farkı sayısı (ekleme / silme / değiştirme)
        private static int Levenshtein(string a, string b)
        {
            var previous = Enumerable.Range(0, b.Length + 1).ToArray();
            for (int i = 1; i <= a.Length; i++)
            {
                var current = new int[b.Length + 1];
                current[0] = i;
                for (int j = 1; j <= b.Length; j++)
                    current[j] = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                previous = current;
            }
            return previous[b.Length];
        }
    }
}
