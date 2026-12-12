// ============================================================
// MinibusNetworkBuilder.cs — İBB'nin minibüs ve taksi dolmuş hatlarını grafa uygular
// İçindekiler:
//   - Plan: her hattın durakları güzergâh boyunca sıralanır, ardışık durak çiftleri (ORS'ye sorulacak parçalar) çıkarılır
//   - Apply: eski (elle yazılmış) minibüs / dolmuş bağlantıları silinir, ORS araç süresi olan parçalar eklenir
//   - OnRoute: güzergâh çizgisinin üstündeki duraklar ve çizgi boyunca konumları
// ============================================================
// Resmî süre yok (kullanıcının kararı: hatlar kalsın, süre OpenRouteService'in araç süresinden). ORS'nin süresi
// trafiksiz yol süresi; canlı trafik Result sayfasında İBB indeksiyle eklenir. Duraklardaki bekleme eklenmez (verisi yok).
// Minibüs: güzergâhtan OnRouteMeters'tan yakın minibüs durakları o hattın durağı (minibüs her durakta durabilir).
// Taksi dolmuş: açıklamasında hat kodu yazan duraklar (çoğu baş ve son durak).
// Aynı adlı ve yakın duraklar (yolun iki yakası) tek durak; adlandırma otobüs duraklarıyla aynı (BusNetworkBuilder.StopNames).
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    public record MinibusSegment(string Line, string Vehicle, string FromName, string ToName, StationPoint From, StationPoint To);

    // Empty: durağı bulunamayan (en az iki durağı olmayan) hatlar
    public record MinibusPlan(List<MinibusSegment> Segments, Dictionary<string, StationPoint> Locations, int Lines, List<string> Empty)
    {
        public static readonly MinibusPlan None = new(new(), new(), 0, new());
    }

    // Missing: ORS süresi olmadığı için eklenemeyen parçalar (kota bitti / anahtar yok / yol bulunamadı)
    // Implausible: ORS süresi gerçekçi olmadığı için eklenmeyen parçalar (OrsTime.IsImplausible)
    public record MinibusUpdate(int Lines, int Links, int Missing, int Implausible = 0);

    public static class MinibusNetworkBuilder
    {
        public static readonly string[] Vehicles = { "Minibüs", "Dolmuş" };

        // Durağın güzergâh çizgisine uzaklığı: duraklar çizginin üstünde ya da yolun kenarında (%88'i 10 m içinde)
        public const double OnRouteMeters = 20;

        // ORS'un ≤ 2 sn dediği araç parçalarının hepsinde iki durak 39 m içinde (Aralık 2026, 253 çift): İBB aynı yeri iki
        // adla kaydetmiş (B34 "Kulaksız" ↔ "Yeni Çeşme", 0,3 m). Graftaki iki durak da bu kadar yakınsa parça eklenir,
        // yoksa hat orada kopardı.
        public const double SameStopMeters = 40;

        private const double MetersPerDegree = 111_320;

        public static MinibusPlan Plan(Graph graph, MinibusData data, IReadOnlyDictionary<string, StationPoint> locations)
        {
            var stops = data.Stops.Select((s, i) => new GtfsStop($"m{i}", $"M{i + 1}", s.Name, s.At.Lat, s.At.Lon)).ToList();
            var minibusStops = stops.Where((_, i) => data.Stops[i].Line == null).ToList();
            var grid = Grid(minibusStops);

            // Hat parçası → güzergâh boyunca sıralı duraklar
            var sequences = new List<(MinibusLine Line, List<GtfsStop> Stops)>();
            foreach (var line in data.Lines)
                foreach (var part in line.Parts)
                {
                    var on = line.Vehicle == "Dolmuş"
                        ? stops.Where((_, i) => data.Stops[i].Line == line.Code)
                               .Select(s => (Stop: s, Along: Project(part, s).Along)).ToList()
                        : OnRoute(part, grid);
                    sequences.Add((line, on.OrderBy(x => x.Along).Select(x => x.Stop).ToList()));
                }

            var used = sequences.SelectMany(s => s.Stops).Distinct().ToList();
            var names = BusNetworkBuilder.StopNames(BusNetworkBuilder.Places(used, sequences.Select(s => (IReadOnlyList<GtfsStop>)s.Stops)), graph, locations);

            var segments = new List<MinibusSegment>();
            var seen = new HashSet<(string, string, string)>();
            foreach (var (line, sequence) in sequences)
                for (int i = 0; i + 1 < sequence.Count; i++)
                {
                    var (a, b) = (sequence[i], sequence[i + 1]);
                    if (names[a.Id] == names[b.Id])
                        continue;   // aynı durağın iki yakası
                    foreach (var (from, to) in new[] { (a, b), (b, a) })
                        if (seen.Add((names[from.Id], names[to.Id], line.Code)))
                            segments.Add(new MinibusSegment(line.Code, line.Vehicle, names[from.Id], names[to.Id], Point(from), Point(to)));
                }

            var served = segments.Select(s => s.Line).ToHashSet();
            var empty = data.Lines.Select(l => l.Code).Distinct().Where(code => !served.Contains(code)).Order().ToList();
            var stopLocations = used.Where(s => !locations.ContainsKey(names[s.Id])).GroupBy(s => names[s.Id])
                .ToDictionary(g => g.Key, g => new StationPoint(g.Key, "", g.Average(s => s.Lat!.Value), g.Average(s => s.Lon!.Value)));
            return new MinibusPlan(segments, stopLocations, served.Count, empty);
        }

        // times: ORS araç süreleri (OrsMatrixService.GetAsync, Driving). Eski minibüs / dolmuş bağlantıları her durumda silinir:
        // süreleri İETT ortalamasıydı ve parçalar gerçek durak aralığı değildi.
        // locations: graftaki durakların konumu (aynı yerdeki iki adın graf düğümleri de yakın mı diye bakılır)
        public static MinibusUpdate Apply(Graph graph, MinibusPlan plan, IReadOnlyDictionary<(StationPoint From, StationPoint To), OrsTime> times,
                                          IReadOnlyDictionary<string, StationPoint>? locations = null)
        {
            StationPoint? At(string name) => locations?.GetValueOrDefault(name) ?? plan.Locations.GetValueOrDefault(name);

            foreach (var vehicle in Vehicles)
                graph.RemoveVehicle(vehicle);

            int links = 0, missing = 0, implausible = 0;
            var lines = new HashSet<string>();
            foreach (var s in plan.Segments)
            {
                if (!times.TryGetValue((s.From, s.To), out var time) || time.Seconds is not double sec)
                {
                    missing++;
                    continue;
                }
                // ORS ≤ 2 sn: İBB'de aynı yerde iki ayrı adla kayıtlı durak (SameStopMeters). Graftaki aynı adlı duraklar
                // birbirine uzak olabildiği için (420 m) iki adın graf konumları da yakın değilse 1 sn'lik sahte bağlantı
                // olurdu: eklenmez. Yakınsa eklenir (hat aynı durakta kopmasın); süre ORS'unki.
                bool sameStop = sec <= OrsTime.ImplausibleSeconds && s.From.MetersTo(s.To) <= SameStopMeters
                                && At(s.FromName) is { } p && At(s.ToName) is { } q && p.MetersTo(q) <= SameStopMeters;
                if (!sameStop && (time.IsImplausible(s.From, s.To) || sec <= OrsTime.ImplausibleSeconds))
                {
                    implausible++;
                    continue;
                }
                graph.AddStop(s.FromName);
                graph.AddStop(s.ToName);
                graph.AddDirected(new Connection
                {
                    From = s.FromName, To = s.ToName, Vehicle = s.Vehicle, Line = s.Line,
                    DurationSec = Math.Max(1, (int)Math.Round(sec))
                });
                links++;
                lines.Add(s.Line);
            }
            return new MinibusUpdate(lines.Count, links, missing, implausible);
        }

        // Güzergâh çizgisinden OnRouteMeters'tan yakın duraklar ve çizgi boyunca konumları (metre). Izgarayla: O(çizgi · yakın durak)
        internal static List<(GtfsStop Stop, double Along)> OnRoute(List<GeoPoint> part, Dictionary<(int, int), List<GtfsStop>> grid)
        {
            var best = new Dictionary<GtfsStop, (double Distance, double Along)>();
            double along = 0;
            for (int i = 0; i + 1 < part.Count; i++)
            {
                var (a, b) = (part[i], part[i + 1]);
                double length = Meters(a, b);
                var (x0, y0) = Cell(a);
                var (x1, y1) = Cell(b);
                for (int x = Math.Min(x0, x1) - 1; x <= Math.Max(x0, x1) + 1; x++)
                    for (int y = Math.Min(y0, y1) - 1; y <= Math.Max(y0, y1) + 1; y++)
                        if (grid.TryGetValue((x, y), out var near))
                            foreach (var stop in near)
                            {
                                var (distance, t) = ToSegment(new GeoPoint(stop.Lat!.Value, stop.Lon!.Value), a, b);
                                if (distance <= OnRouteMeters && (!best.TryGetValue(stop, out var old) || distance < old.Distance))
                                    best[stop] = (distance, along + t * length);
                            }
                along += length;
            }
            return best.Select(kv => (kv.Key, kv.Value.Along)).ToList();
        }

        // Durağın çizgi boyunca konumu (taksi dolmuş: durak çizgiden uzakta, cepte olabilir)
        internal static (double Distance, double Along) Project(List<GeoPoint> part, GtfsStop stop)
        {
            var p = new GeoPoint(stop.Lat!.Value, stop.Lon!.Value);
            (double Distance, double Along) best = (double.MaxValue, 0);
            double along = 0;
            for (int i = 0; i + 1 < part.Count; i++)
            {
                double length = Meters(part[i], part[i + 1]);
                var (distance, t) = ToSegment(p, part[i], part[i + 1]);
                if (distance < best.Distance)
                    best = (distance, along + t * length);
                along += length;
            }
            return best;
        }

        internal static Dictionary<(int, int), List<GtfsStop>> Grid(IEnumerable<GtfsStop> stops) =>
            stops.Where(s => s.Lat != null).GroupBy(s => Cell(new GeoPoint(s.Lat!.Value, s.Lon!.Value)))
                .ToDictionary(g => g.Key, g => g.ToList());

        // ~100 m'lik hücreler (İstanbul enleminde)
        private static (int, int) Cell(GeoPoint p) => ((int)Math.Floor(p.Lat * 1000), (int)Math.Floor(p.Lon * 1000 * 0.755));

        // p'nin a–b doğru parçasına uzaklığı (m) ve parçadaki yeri (0..1). Kısa mesafede düzlem yaklaşımı yeterli
        private static (double Distance, double T) ToSegment(GeoPoint p, GeoPoint a, GeoPoint b)
        {
            double k = Math.Cos(a.Lat * Math.PI / 180);
            double ax = a.Lon * k, ay = a.Lat, bx = b.Lon * k, by = b.Lat, px = p.Lon * k, py = p.Lat;
            double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            double t = len2 == 0 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0, 1);
            return (Math.Sqrt(Math.Pow(px - ax - t * dx, 2) + Math.Pow(py - ay - t * dy, 2)) * MetersPerDegree, t);
        }

        private static double Meters(GeoPoint a, GeoPoint b) =>
            new StationPoint("", "", a.Lat, a.Lon).MetersTo(new StationPoint("", "", b.Lat, b.Lon));

        private static StationPoint Point(GtfsStop s) => new(s.Name, "", s.Lat!.Value, s.Lon!.Value);
    }
}
