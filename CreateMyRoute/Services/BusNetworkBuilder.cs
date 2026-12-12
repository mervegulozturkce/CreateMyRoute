// ============================================================
// BusNetworkBuilder.cs — İETT'nin otobüs ve metrobüs hatlarını (GTFS) grafa uygular
// İçindekiler:
//   - BusUpdate: eklenen hat / durak sayısı, otobüs ortalaması, bağlantısı kalmayan eski duraklar, durak konumları,
//     tarife gününe göre çalışmayan bağlantılar, bağlantılardan geçiş saatleri (durakta bekleme)
//   - AddPasses: seferlerin bağlantılara giriş saatleri (GtfsTrip.PassAt), bir tarife gününün tablosuna
//   - Apply: eski (elle yazılmış) otobüs / metrobüs hatları silinir, İETT'ninkiler eklenir; sefer süresi
//     duraklar arasına mesafeyle orantılı bölünür (DistanceShare, Gaps)
//   - Places: aynı adlı duraklar birbirine yakınsa tek durak (yolun iki yakası, aynı meydan)
//   - StopNames: graftaki durak adları (istasyonla birleşme, aynı adlı uzak duraklara durak kodu)
// ============================================================
// İETT'de durak yöne göre ayrı kayıtlı (yolun iki yakası). Grafta durak adı aranıyor, bu yüzden aynı adlı
// ve birbirine RailNetworkBuilder.SameStationMeters'tan yakın duraklar tek durak olur. Aynı adlı ama uzak duraklar
// ("Atatürk Caddesi" şehirde 18 ayrı yerde) durak koduyla ayrılır: "Atatürk Caddesi (100031)".
// Aynı adlı raylı istasyona yakın otobüs durağı o istasyonla aynı durak olur (aktarma), uzaksa olmaz.
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // AverageSegmentSeconds: bütün otobüs hatlarının durak arası ortalaması (bilgi için, log'a yazılır).
    // Locations: graftaki otobüs duraklarının konumu (raylı istasyonla birleşenler hariç: onların konumu istasyonunki).
    // NotRunning: tarife günü → o gün hiçbir seferi geçmeyen bağlantılar (hat, durak, durak; iki yön de)
    // Departures: tarife günü → bağlantılardan geçiş saatleri (durakta bekleme için; GtfsTrip.PassAt)
    public record BusUpdate(int Lines, int Stops, double AverageSegmentSeconds, List<string> Orphans,
                            Dictionary<string, StationPoint> Locations,
                            Dictionary<ServiceDay, HashSet<(string Line, string From, string To)>> NotRunning,
                            Dictionary<ServiceDay, Timetable> Departures)
    {
        public static readonly BusUpdate None = new(0, 0, 0, new(), new(), new(), new());
    }

    public static class BusNetworkBuilder
    {
        // Raylı hatla aynı kodlu İETT otobüsünün adına eklenen: "M5" → "M5 (İETT)"
        public const string SameNameSuffix = " (İETT)";

        // locations: graftaki raylı durakların konumları (RailUpdate.Locations)
        public static BusUpdate Apply(Graph graph, GtfsData data, IReadOnlyDictionary<string, StationPoint> locations)
        {
            if (data.Routes.Count == 0)
                return BusUpdate.None;

            // Eski otobüs / metrobüs hatları ve onlara bağlı duraklar
            var oldLines = graph.GetLines().Where(l => l.Vehicle is "Otobüs" or "Metrobüs").Select(l => l.Line).ToHashSet();
            var oldStops = graph.Stops.Where(s => graph.GetNeighbors(s).Any(c => oldLines.Contains(c.Line))).ToList();
            foreach (var line in oldLines)
                graph.RemoveLine(line);
            // İETT'de raylı hatla aynı kodlu otobüs hatları var ("M5": M5 metrosuna alternatif Samandıra–Üsküdar otobüsü).
            // Aynı ad kalırsa graf ikisini tek hat sanar, metro ile otobüs arasında aktarmasız gidip gelir: otobüse ek alır
            var railCodes = graph.GetLines().Where(l => l.Vehicle is not ("Otobüs" or "Metrobüs")).Select(l => l.Line).ToHashSet();

            var used = data.Routes.SelectMany(r => r.StopIds).Distinct().Where(data.Stops.ContainsKey).Select(id => data.Stops[id]).ToList();
            var trips = data.Routes.Select(r => r.StopIds.Where(data.Stops.ContainsKey).Select(id => data.Stops[id]).ToList());
            var names = StopNames(Places(used, trips), graph, locations);

            var added = new HashSet<(string, string, string)>();
            // Bağlantının tarife günleri: onu kullanan bütün hat çeşitlerinin (gidiş, dönüş, kısa sefer) günleri birleşir.
            // null: günü bilinmeyen bir çeşit de geçiyor, her gün çalışıyor sayılır.
            var linkDays = new Dictionary<(string, string, string), HashSet<ServiceDay>?>();
            var departures = Enum.GetValues<ServiceDay>().ToDictionary(day => day, _ => new Timetable());
            var links = new List<PassLink>();   // geçiş saatleri sonra, tarife günleri paralel doldurulur
            int lines = 0;
            foreach (var original in data.Routes.OrderByDescending(r => r.Trips))
            {
                var route = railCodes.Contains(original.Line) ? original with { Line = original.Line + SameNameSuffix } : original;
                // Graftaki durak adı ve İETT dizisindeki sırası (geçiş saati sıradan hesaplanır)
                var at = route.StopIds.Select((id, k) => (Id: id, K: k)).Where(s => names.ContainsKey(s.Id)).ToList();
                var stops = at.Select(s => names[s.Id]).ToList();
                // Her İETT durağına kadarki pay: sefer süresi duraklar arasına mesafeyle orantılı (DistanceShare)
                var share = DistanceShare.Cumulative(Gaps(route.StopIds, data.Stops));
                bool any = false;
                double pending = 0;   // aynı durağa düşen ardışık duraklarda süre bir sonrakine eklenir
                for (int i = 0; i + 1 < stops.Count; i++)
                {
                    pending += route.TripSeconds * (share[at[i + 1].K] - share[at[i].K]);
                    if (stops[i] == stops[i + 1])
                        continue;
                    AddDays(linkDays, (route.Line, stops[i], stops[i + 1]), route.Days);
                    links.Add(new PassLink(route, stops[i], stops[i + 1], share[at[i].K], share[at[i + 1].K]));
                    if (added.Add((stops[i], stops[i + 1], route.Line)) && added.Add((stops[i + 1], stops[i], route.Line)))
                    {
                        foreach (var stop in new[] { stops[i], stops[i + 1] })
                            graph.AddStop(stop);
                        graph.AddConnection(new Connection
                        {
                            From = stops[i], To = stops[i + 1], Vehicle = route.Vehicle, Line = route.Line,
                            DurationSec = (int)Math.Round(pending)
                        });
                        any = true;
                    }
                    pending = 0;
                }
                if (any)
                    lines++;
            }

            // Her tarife gününün tablosu ayrı: günler paralel doldurulur (her tabloya ekleme sırası sırayla doldurmakla aynı)
            Parallel.ForEach(departures, d => AddPasses(d.Value, d.Key, links));

            // Bütün otobüs hatlarının durak arası ortalaması (durak arası sayısıyla ağırlıklı)
            var bus = data.Routes.Where(r => r.Vehicle == "Otobüs").ToList();
            double average = bus.Sum(r => r.TripSeconds) / bus.Sum(r => r.StopIds.Count - 1);

            var orphans = oldStops.Where(s => graph.GetNeighbors(s).Count == 0).ToList();
            // Durağın konumu: o ada bağlanan İETT kayıtlarının ortası (yolun iki yakası tek durak)
            var busLocations = used.Where(s => s.Lat != null && names.ContainsKey(s.Id) && !locations.ContainsKey(names[s.Id]))
                .GroupBy(s => names[s.Id])
                .ToDictionary(g => g.Key, g => new StationPoint(g.Key, "", g.Average(s => s.Lat!.Value), g.Average(s => s.Lon!.Value)));
            var notRunning = Enum.GetValues<ServiceDay>().ToDictionary(day => day, day => linkDays
                .Where(l => l.Value != null && !l.Value.Contains(day))
                .SelectMany(l => new[] { l.Key, (l.Key.Item1, l.Key.Item3, l.Key.Item2) })
                .ToHashSet());
            return new BusUpdate(lines, names.Values.Distinct().Count(), average, orphans, busLocations, notRunning, departures);
        }

        // Hattın bütün seferlerinin bu bağlantıya giriş saatleri ve bağlantıdaki süreleri (fromShare / toShare: iki durağa
        // kadarki pay), seferin tarife günlerinin tablolarına. Süre seferin kendisinden: sabah ve akşam seferi farklı.
        // Bir tarife gününün (day) tablosuna, o gün çalışan seferler; bağlantının geçişleri tabloya toplu eklenir
        private static void AddPasses(Timetable table, ServiceDay day, List<PassLink> links)
        {
            var passes = new List<(int, int)>();
            foreach (var link in links)
            {
                passes.Clear();
                foreach (var trip in link.Route.Schedule ?? Enumerable.Empty<GtfsTrip>())
                {
                    if (trip.Days != null && !trip.Days.Contains(day))
                        continue;
                    int pass = trip.PassAt(link.FromShare);
                    passes.Add((pass, trip.PassAt(link.ToShare) - pass));
                }
                table.AddRange(link.Route.Line, link.From, link.To, passes);
            }
        }

        // Geçiş saatleri yazılacak bağlantı: hat çeşidi, iki durak ve iki durağa kadarki pay
        private sealed record PassLink(GtfsRoute Route, string From, string To, double FromShare, double ToShare);

        // Ardışık İETT durakları arası kuş uçuşu mesafe; durak ya da konumu yoksa null (DistanceShare eşit böler)
        private static List<double?> Gaps(List<string> stopIds, Dictionary<string, GtfsStop> stops)
        {
            var points = stopIds.Select(id => stops.GetValueOrDefault(id)).Select(s => s?.Lat != null ? s : null).ToList();
            return points.Zip(points.Skip(1), (a, b) => a != null && b != null ? Meters(a, b) : (double?)null).ToList();
        }

        // Aynı adlı duraklardan birbirine yakın olanlar bir yer: durak bir yere ancak oradaki BÜTÜN duraklara
        // SameStationMeters'tan yakınsa ve hiçbiriyle bir seferde art arda gelmiyorsa girer (birden çok yere girebiliyorsa en
        // yakınına). Konumu bozuk durak tek başına bir yer olur.
        // Neden (kullanıcının kararı, Aralık 2026): eskiden zincirleme birleşiyordu (A–B yakın, B–C yakın → A, B, C bir yer)
        // ve aynı caddede arka arkaya duran aynı adlı duraklar (Silivri'de 13 "Turgut Özal Bulvarı", 100–200 m arayla;
        // yol boyu "Minibüs Durağı"lar) tek durak oluyordu. Durağın konumu grubun ortası olduğu için süre (durağın kendi
        // noktasından) ile konum tutmuyor, 241 m'ye 2 sn (434 km/sa) gibi hızlar çıkıyor, rota durağın içinde yüzlerce metre
        // atlıyordu. Bir seferde art arda gelen iki durak ayrı yerdir (araç aralarında yol alıyor). Aynı seferde geçilen
        // her çift ayrılmaz: ring hatlar yolun iki yakasından da geçiyor (İETT'de 2.784 aynı seferli çiftin 2.574'ü art arda
        // değil, 1.654'ü 50 m'den yakın karşı yaka), onlar birleşmeye devam eder.
        // trips: her seferin (hat yönünün) sıralı durakları
        internal static List<List<GtfsStop>> Places(IEnumerable<GtfsStop> stops, IEnumerable<IReadOnlyList<GtfsStop>>? trips = null)
        {
            var apart = SameTripPairs(trips ?? Enumerable.Empty<IReadOnlyList<GtfsStop>>());
            var places = new List<List<GtfsStop>>();
            foreach (var sameName in stops.GroupBy(s => RailNetworkBuilder.Norm(s.Name)))
            {
                var groups = new List<List<GtfsStop>>();
                foreach (var stop in sameName.OrderBy(s => s.Code))
                {
                    var near = groups.Where(g => g.All(o => Meters(o, stop) <= RailNetworkBuilder.SameStationMeters
                                                            && !apart.Contains((o.Id, stop.Id))))
                        .MinBy(g => g.Min(o => Meters(o, stop)));
                    if (near == null)
                        groups.Add(new List<GtfsStop> { stop });
                    else
                        near.Add(stop);
                }
                places.AddRange(groups);
            }
            return places;
        }

        // Bir seferde art arda gelen aynı adlı durak çiftleri (iki sırayla da)
        private static HashSet<(string, string)> SameTripPairs(IEnumerable<IReadOnlyList<GtfsStop>> trips)
        {
            var pairs = new HashSet<(string, string)>();
            foreach (var trip in trips)
                for (int i = 0; i + 1 < trip.Count; i++)
                    if (trip[i].Id != trip[i + 1].Id && RailNetworkBuilder.Norm(trip[i].Name) == RailNetworkBuilder.Norm(trip[i + 1].Name))
                    {
                        pairs.Add((trip[i].Id, trip[i + 1].Id));
                        pairs.Add((trip[i + 1].Id, trip[i].Id));
                    }
            return pairs;
        }

        // GTFS durak numarası → graftaki durak adı. Sırayla:
        //   1. Aynı adlı, konumu bilinen bir durak (raylı istasyon) bu yere yakınsa onun adı: aktarma
        //   2. Bu ad şehirde tek yerdeyse: adın kendisi (grafta konumu bilinmeyen aynı adlı durak varsa onunla birleşir:
        //      vapur iskelesi, minibüs durağı, gezi yerinin durağı)
        //   3. Aynı ad başka yerlerde de varsa ya da aynı adlı istasyon uzaktaysa: "Ad (durak kodu)"
        internal static Dictionary<string, string> StopNames(List<List<GtfsStop>> places, Graph graph,
                                                             IReadOnlyDictionary<string, StationPoint> locations)
        {
            var graphNames = graph.Stops.ToLookup(RailNetworkBuilder.Norm);
            var placesPerName = places.GroupBy(p => RailNetworkBuilder.Norm(p[0].Name)).ToDictionary(g => g.Key, g => g.Count());

            var result = new Dictionary<string, string>();
            var taken = new HashSet<string>();
            foreach (var place in places.OrderBy(p => p.Min(s => s.Code)))
            {
                string key = RailNetworkBuilder.Norm(place[0].Name);
                var sameName = graphNames[key].ToList();

                // İstasyona yakın birden fazla yer (meydanın iki ucu) aynı istasyonla birleşebilir
                string? name = sameName.FirstOrDefault(n => locations.TryGetValue(n, out var at) &&
                                                            place.Any(s => Meters(s, at) <= RailNetworkBuilder.SameStationMeters));
                if (name == null)
                {
                    if (placesPerName[key] == 1 && !sameName.Any(locations.ContainsKey))
                        name = sameName.FirstOrDefault() ?? place[0].Name;
                    if (name == null || !taken.Add(name))
                    {
                        name = $"{place[0].Name} ({place.Min(s => s.Code)})";
                        taken.Add(name);
                    }
                }

                foreach (var stop in place)
                    result[stop.Id] = name;
            }
            return result;
        }

        // İki yön aynı bağlantı: anahtar durak adlarının sırasına göre
        private static void AddDays(Dictionary<(string, string, string), HashSet<ServiceDay>?> linkDays,
                                    (string Line, string A, string B) link, IReadOnlySet<ServiceDay>? days)
        {
            var key = string.CompareOrdinal(link.A, link.B) < 0 ? (link.Line, link.A, link.B) : (link.Line, link.B, link.A);
            if (!linkDays.TryGetValue(key, out var known))
                linkDays[key] = days?.ToHashSet();
            else if (known != null)
            {
                if (days == null)
                    linkDays[key] = null;
                else
                    known.UnionWith(days);
            }
        }

        private static double Meters(GtfsStop a, GtfsStop b) =>
            a.Lat == null || b.Lat == null ? double.MaxValue : Point(a).MetersTo(Point(b));

        private static double Meters(GtfsStop a, StationPoint b) =>
            a.Lat == null ? double.MaxValue : Point(a).MetersTo(b);

        private static StationPoint Point(GtfsStop s) => new(s.Name, "", s.Lat!.Value, s.Lon!.Value);
    }
}
