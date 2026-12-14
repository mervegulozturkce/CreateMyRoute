// ============================================================
// RouteMap.cs — rotayı haritada çizmek için veri (wwwroot/js/route-map.js çizer)
// İçindekiler:
//   - MapLeg / MapMarker / MapData: hat hat çizgiler (durak konumlarıyla) ve işaretler
//   - For: bir rotanın haritası (başlangıç, varış, aktarma durakları)
//   - ForTour: gezi rotasının haritası (bacaklar + gezilecek yerlerin durakları)
//   - ForCandidates: öneri haritası (uğramadan giden rota + önerilen bütün yerler, kategoriye göre renkli)
//   - ForCar: arabayla yolun haritası (OpenRouteService'in yol çizgisi)
//   - ForTourTaxi: gezinin taksiyle yolculukları (her yer arası ayrı taksi, ORS çizgisi) + gezilecek yerler
//   - ToJson: sayfaya gömülen JSON
// ============================================================
// Çizgiler duraktan durağa düz çizilir: elimizde hatların gerçek yol şekli (GTFS shapes) yok. Konumu bilinmeyen
// durak atlanır ve sayılır (ekranda not).

using System.Text.Json;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Aynı hatla gidilen parça: sırayla durakların konumu ([enlem, boylam])
    public class MapLeg(string vehicle, string line, string from)
    {
        public string Vehicle { get; } = vehicle;
        public string Line { get; } = line;
        public string From { get; } = from;
        public string To { get; set; } = from;
        public List<double[]> Points { get; } = new();
    }

    // İşaret: Kind = "start" | "end" | "transfer" | "place" | "candidate"
    // Groups: o duraktaki önerilen yerlerin kategorileri (haritada renkleri ve renk açıklaması); Name satır satır olabilir ("\n")
    public record MapMarker(string Kind, string Name, double[] Point, string[]? Groups = null);

    public class MapData
    {
        public List<MapLeg> Legs { get; } = new();
        public List<MapMarker> Markers { get; } = new();
        // Konumu bilinmediği için haritada atlanan duraklar
        public SortedSet<string> MissingStops { get; } = new();
    }

    public static class RouteMap
    {
        public const string CarVehicle = "Araba";

        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        // Bir rotanın haritası
        public static MapData For(RouteResult route, Func<string, (double Lat, double Lon)?> locate)
        {
            var map = new MapData();
            AddLegs(map, route, locate);
            AddMarker(map, "start", route.Steps.FirstOrDefault()?.From, locate);
            AddMarker(map, "end", route.Steps.LastOrDefault()?.To, locate);
            return map;
        }

        // Gezi rotasının haritası: bütün bacaklar, gezilecek yerler (yerin bağlı olduğu durakta), başlangıç ve varış
        public static MapData ForTour(TourResult tour, Func<string, (double Lat, double Lon)?> locate)
        {
            var map = new MapData();
            foreach (var leg in tour.Legs)
            {
                AddLegs(map, leg.Route, locate);
                if (leg.Visit != null)
                    AddMarker(map, "place", leg.Visit.Stop, locate, leg.Visit.Label);
            }
            AddMarker(map, "start", tour.Legs.SelectMany(l => l.Route.Steps).FirstOrDefault()?.From, locate);
            AddMarker(map, "end", tour.Legs.SelectMany(l => l.Route.Steps).LastOrDefault()?.To, locate);
            return map;
        }

        // Öneri haritası: hiçbir yere uğramadan giden rota + önerilen bütün yerler (yerin bağlı olduğu durakta).
        // Aynı durağa bağlı yerler tek işarette toplanır (üst üste binmesin); işaret oradaki kategorilerin renginde
        // (birden çok kategori varsa dilimli)
        public static MapData ForCandidates(RouteResult direct, Dictionary<string, List<PlaceCandidate>> candidates,
                                            Func<string, (double Lat, double Lon)?> locate)
        {
            var map = For(direct, locate);
            var byStop = candidates.SelectMany(kv => kv.Value.Select(c => (Category: kv.Key, Candidate: c)))
                                   .GroupBy(x => x.Candidate.Place.Stop);
            foreach (var group in byStop)
            {
                if (locate(group.Key) is not { } p)
                {
                    map.MissingStops.Add(group.Key);
                    continue;
                }
                string name = string.Join("\n", group.Select(x =>
                    $"{x.Candidate.Place.Label} ({x.Category}, +{Duration.Format(x.Candidate.DetourMinutes)} yol)"));
                map.Markers.Add(new MapMarker("candidate", $"{group.Key}\n{name}", new[] { p.Lat, p.Lon },
                                           group.Select(x => x.Category).Distinct().ToArray()));
            }
            return map;
        }

        // Arabayla yol: ORS'nin çizgisi tek parça ("Araba"), başlangıç ve varış işaretli
        public static MapData ForCar(CarRoute car, string from, string to)
        {
            var map = new MapData();
            var leg = new MapLeg(CarVehicle, "", from) { To = to };
            leg.Points.AddRange(car.Points);
            map.Legs.Add(leg);
            map.Markers.Add(new MapMarker("start", from, car.Points[0]));
            map.Markers.Add(new MapMarker("end", to, car.Points[^1]));
            return map;
        }

        // Gezi taksiyle: her yolculuk ayrı "Araba" çizgisi (ORS), gezilecek yerler yerin bağlı olduğu durakta
        public static MapData ForTourTaxi(List<CarRoute> rides, TourResult tour, string from, string to,
                                          Func<string, (double Lat, double Lon)?> locate)
        {
            var map = new MapData();
            foreach (var ride in rides.Where(r => r.Points.Count >= 2))
            {
                var leg = new MapLeg(CarVehicle, "", "");
                leg.Points.AddRange(ride.Points);
                map.Legs.Add(leg);
            }
            foreach (var place in tour.Legs.Select(l => l.Visit).OfType<Place>())
                AddMarker(map, "place", place.Stop, locate, place.Label);
            var points = rides.SelectMany(r => r.Points).ToList();
            if (points.Count > 0)
            {
                map.Markers.Add(new MapMarker("start", from, points[0]));
                map.Markers.Add(new MapMarker("end", to, points[^1]));
            }
            return map;
        }

        public static string ToJson(MapData map) =>
            JsonSerializer.Serialize(new { map.Legs, map.Markers, MissingStops = map.MissingStops.Count }, Json);

        // Rotayı ekrandaki gibi hat hat parçalara böler (RouteResult.GetLegs ile aynı kural: hat ya da araç değişince
        // ya da aynı hatta yeniden binilince yeni parça); ilk parça dışındaki her parçanın başı aktarma durağıdır
        private static void AddLegs(MapData map, RouteResult route, Func<string, (double Lat, double Lon)?> locate)
        {
            MapLeg? current = null;
            for (int i = 0; i < route.Steps.Count; i++)
            {
                var s = route.Steps[i];
                if (current == null || current.Line != s.Line || current.Vehicle != s.Vehicle || route.Boardings.ContainsKey(i))
                {
                    if (current != null && s.Vehicle != WalkingNetworkBuilder.Vehicle)
                        AddMarker(map, "transfer", s.From, locate, $"{s.From}: {s.Line} ({s.Vehicle})");
                    current = new MapLeg(s.Vehicle, s.Line, s.From);
                    map.Legs.Add(current);
                    AddPoint(map, current, s.From, locate);
                }
                current.To = s.To;
                AddPoint(map, current, s.To, locate);
            }
        }

        private static void AddPoint(MapData map, MapLeg leg, string stop, Func<string, (double Lat, double Lon)?> locate)
        {
            if (locate(stop) is { } p)
                leg.Points.Add(new[] { p.Lat, p.Lon });
            else
                map.MissingStops.Add(stop);
        }

        private static void AddMarker(MapData map, string kind, string? stop, Func<string, (double Lat, double Lon)?> locate, string? name = null)
        {
            if (stop != null && locate(stop) is { } p)
                map.Markers.Add(new MapMarker(kind, name ?? stop, new[] { p.Lat, p.Lon }));
        }
    }
}
