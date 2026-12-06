// ============================================================
// BusNetworkBuilder.cs — İETT'nin otobüs ve metrobüs hatlarını (GTFS) grafa uygular
// İçindekiler:
//   - BusUpdate: eklenen hat / durak sayısı, otobüs ortalaması, bağlantısı kalmayan eski duraklar, durak konumları
//   - Apply: eski (elle yazılmış) otobüs / metrobüs hatları silinir, İETT'ninkiler eklenir;
//     minibüs ve dolmuşa otobüs ortalaması verilir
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
    // AverageSegmentSeconds: bütün otobüs hatlarının durak arası ortalaması (minibüs / dolmuşa verilir).
    // Locations: graftaki otobüs duraklarının konumu (raylı istasyonla birleşenler hariç: onların konumu istasyonunki)
    public record BusUpdate(int Lines, int Stops, double AverageSegmentSeconds, List<string> Orphans,
                            Dictionary<string, StationPoint> Locations)
    {
        public static readonly BusUpdate None = new(0, 0, 0, new(), new());
    }

    public static class BusNetworkBuilder
    {
        // Minibüs ve dolmuşun resmî verisi yok; otobüs ortalaması kullanılır (kullanıcının kararı), ekranda belirtilir
        public static readonly string[] AverageVehicles = { "Minibüs", "Dolmuş" };

        // locations: graftaki raylı durakların konumları (RailUpdate.Locations)
        public static BusUpdate Apply(Graph graph, GtfsData data, IReadOnlyDictionary<string, StationPoint> locations)
        {
            if (data.Routes.Count == 0)
                return BusUpdate.None;

            // Eski otobüs / metrobüs hatları ve onlara bağlı duraklar
            var oldLines = graph.GetLines().Where(l => l.Vehicle is "Otobüs" or "Metrobüs").Select(l => l.Line).Distinct().ToList();
            var oldStops = graph.Stops.Where(s => graph.GetNeighbors(s).Any(c => oldLines.Contains(c.Line))).ToList();
            foreach (var line in oldLines)
                graph.RemoveLine(line);

            var used = data.Routes.SelectMany(r => r.StopIds).Distinct().Where(data.Stops.ContainsKey).Select(id => data.Stops[id]).ToList();
            var names = StopNames(Places(used), graph, locations);

            var added = new HashSet<(string, string, string)>();
            int lines = 0;
            foreach (var route in data.Routes.OrderByDescending(r => r.Trips))
            {
                var stops = route.StopIds.Where(names.ContainsKey).Select(id => names[id]).ToList();
                bool any = false;
                double pending = 0;   // aynı durağa düşen ardışık duraklarda süre bir sonrakine eklenir
                for (int i = 0; i + 1 < stops.Count; i++)
                {
                    pending += route.SegmentSeconds;
                    if (stops[i] == stops[i + 1])
                        continue;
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

            // Minibüs / dolmuş: bütün otobüs hatlarının durak arası ortalaması (durak arası sayısıyla ağırlıklı)
            var bus = data.Routes.Where(r => r.Vehicle == "Otobüs").ToList();
            double average = bus.Sum(r => r.TripSeconds) / bus.Sum(r => r.StopIds.Count - 1);
            foreach (var vehicle in AverageVehicles)
                graph.SetVehicleDuration(vehicle, (int)Math.Round(average));

            var orphans = oldStops.Where(s => graph.GetNeighbors(s).Count == 0).ToList();
            // Durağın konumu: o ada bağlanan İETT kayıtlarının ortası (yolun iki yakası tek durak)
            var busLocations = used.Where(s => s.Lat != null && names.ContainsKey(s.Id) && !locations.ContainsKey(names[s.Id]))
                .GroupBy(s => names[s.Id])
                .ToDictionary(g => g.Key, g => new StationPoint(g.Key, "", g.Average(s => s.Lat!.Value), g.Average(s => s.Lon!.Value)));
            return new BusUpdate(lines, names.Values.Distinct().Count(), average, orphans, busLocations);
        }

        // Aynı adlı duraklardan birbirine yakın olanlar bir yer (zincirleme: A–B yakın, B–C yakın → A, B, C bir yer).
        // Konumu bozuk durak tek başına bir yer olur.
        internal static List<List<GtfsStop>> Places(IEnumerable<GtfsStop> stops)
        {
            var places = new List<List<GtfsStop>>();
            foreach (var sameName in stops.GroupBy(s => RailNetworkBuilder.Norm(s.Name)))
            {
                var groups = new List<List<GtfsStop>>();
                foreach (var stop in sameName.OrderBy(s => s.Code))
                {
                    var near = groups.Where(g => g.Any(o => Meters(o, stop) <= RailNetworkBuilder.SameStationMeters)).ToList();
                    if (near.Count == 0)
                        groups.Add(new List<GtfsStop> { stop });
                    else
                    {
                        near[0].Add(stop);
                        foreach (var other in near.Skip(1))   // iki grubu birleştiren durak
                        {
                            near[0].AddRange(other);
                            groups.Remove(other);
                        }
                    }
                }
                places.AddRange(groups);
            }
            return places;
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

        private static double Meters(GtfsStop a, GtfsStop b) =>
            a.Lat == null || b.Lat == null ? double.MaxValue : Point(a).MetersTo(Point(b));

        private static double Meters(GtfsStop a, StationPoint b) =>
            a.Lat == null ? double.MaxValue : Point(a).MetersTo(b);

        private static StationPoint Point(GtfsStop s) => new(s.Name, "", s.Lat!.Value, s.Lon!.Value);
    }
}
