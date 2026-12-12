// ============================================================
// FerryNetworkBuilder.cs — Şehir Hatları'nın resmî tarifesindeki vapur hatlarını grafa uygular
// İçindekiler:
//   - FerryUpdate: eklenen hat ve bağlantı sayısı, eski süresiyle bırakılan hatlar, yeni iskeleler, adı ayrılan iskeleler
//   - Apply: eski (elle yazılmış) vapur bağlantıları silinir, tarifedeki iskele arası süreler eklenir;
//     iskeleden kalkış saatleri tarife gününe göre tabloya (durakta bekleme)
//   - PierNames: tarifedeki iskele adının graftaki adı
// ============================================================
// Kullanıcının kararları (Aralık 2026):
//   - Tarifede süresi olmayan eski hatlar (iki iskeleli hatlar, Kartal–Adalar ve başka şirketlerin hatları) eski
//     elle yazılmış süresiyle kalır, ekranda "doğrulanmadı" notu gösterilir. Bırakılan hat sadece iki iskeleli eski hattır
//     ve iki iskelesine birden uğrayan resmî bir hat yoksa bırakılır (varsa yolculuk resmî hatla yapılır).
//   - İki iskeleli resmî hatların (Kadıköy–Beşiktaş vb.) tarifesinde yalnızca kalkış saatleri var: resmî kalkış saatleriyle,
//     eski (elle yazılmış) bağlantının süresiyle eklenir, ekranda "doğrulanmadı" notu (Aralık 2026). Eski süresi olmayanlar
//     (Üsküdar–Aşiyan vb.) eklenmez.
// İskele adı: graftaki aynı adlı iskele ya da durak. Aynı adlı raylı istasyon iskeleden SameStationMeters'tan uzaksa
// iskele "X İskelesi" adını alır (Bostancı Marmaray ile Bostancı iskelesi ayrı yer): aralarındaki aktarma yürüme olur.
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;

namespace CreateMyRoute.Services
{
    // Departures: tarife günü → iskeleden kalkış saatleri (durakta bekleme için)
    // NoDuration: kalkış saatleri tarifede olan ama süresi hiç bilinmediği için eklenmeyen iki iskeleli hatlar
    public record FerryUpdate(int Lines, int Links, List<string> Kept, List<string> NewPiers, List<string> Renamed,
                              Dictionary<ServiceDay, Timetable> Departures, List<string>? NoDuration = null)
    {
        public static readonly FerryUpdate None = new(0, 0, new(), new(), new(), new());
    }

    public static class FerryNetworkBuilder
    {
        public const string Vehicle = "Vapur";
        public const string PierSuffix = " İskelesi";

        // piers: İBB iskele konumları (PierService); stations: raylı istasyonların konumları (RailNetworkBuilder)
        public static FerryUpdate Apply(Graph graph, FerryTimetable timetable, IReadOnlyList<StationPoint> piers,
            IReadOnlyDictionary<string, StationPoint> stations)
        {
            var lines = timetable.Lines.Where(l => l.Segments.Count > 0).ToList();
            if (lines.Count == 0)
                return FerryUpdate.None;

            // Eski vapur hatları: hat → iskeleleri
            var old = graph.Stops.SelectMany(graph.GetNeighbors).Where(c => c.Vehicle == Vehicle).ToList();
            var oldStops = old.GroupBy(c => c.Line).ToDictionary(g => g.Key, g => g.SelectMany(c => new[] { c.From, c.To }).ToHashSet());

            // İki iskeleli resmî hatlar: kalkış saatleri var, iskele arası süre yok
            var twoPier = timetable.Lines.Where(l => l.Segments.Count == 0 && l.Departures is { Count: > 0 }).ToList();
            var names = PierNames(graph, lines.Concat(twoPier), piers, stations);
            var renamed = names.Where(kv => kv.Value.EndsWith(PierSuffix)).Select(kv => kv.Value).Distinct().Order().ToList();

            // Bırakılacak eski hatlar: iki iskeleli ve iki iskelesine birden uğrayan resmî hat yok
            var served = lines.Select(l => l.Segments.SelectMany(s => new[] { Key(s.From), Key(s.To) }).ToHashSet()).ToList();
            var kept = oldStops.Where(kv => kv.Value.Count == 2 && !served.Any(set => kv.Value.All(s => set.Contains(Key(s)))))
                .Select(kv => kv.Key).Order().ToList();
            // İki iskeleli resmî hattın her yönü: eski (elle yazılmış) bağlantının süresiyle
            var timedOld = new List<(FerryLine Line, string From, string To, int Seconds)>();
            var noDuration = new List<string>();
            foreach (var line in twoPier)
            {
                bool any = false;
                foreach (var (a, b) in line.Departures!.Select(d => (d.From, d.To)).Distinct())
                    if (old.FirstOrDefault(c => Key(c.From) == Key(a) && Key(c.To) == Key(b)) is Connection was)
                    {
                        timedOld.Add((line, names[a], names[b], was.DurationSec));
                        any = true;
                    }
                if (any)
                    kept.Add(line.Name);
                else
                    noDuration.Add(line.Name);
            }
            var covered = timedOld.Select(t => (Key(t.From), Key(t.To))).ToHashSet();
            var keptLinks = old.Where(c => kept.Contains(c.Line) && !covered.Contains((Key(c.From), Key(c.To)))).ToList();
            kept = kept.Where(l => timedOld.Any(t => t.Line.Name == l) || keptLinks.Any(c => c.Line == l)).Distinct().Order().ToList();

            graph.RemoveVehicle(Vehicle);
            var before = graph.Stops.ToHashSet();
            var byOldName = names.GroupBy(kv => Key(kv.Key)).ToDictionary(g => g.Key, g => g.First().Value);
            foreach (var t in timedOld)
            {
                graph.AddStop(t.From);
                graph.AddStop(t.To);
                graph.AddDirected(new Connection { From = t.From, To = t.To, Vehicle = Vehicle, Line = t.Line.Name, DurationSec = t.Seconds });
            }
            foreach (var c in keptLinks)
            {
                // Eski hattın iskelesinin adı ayrıldıysa ("Bostancı" → "Bostancı İskelesi") yeni adına bağlanır
                string from = byOldName.GetValueOrDefault(Key(c.From), c.From), to = byOldName.GetValueOrDefault(Key(c.To), c.To);
                graph.AddStop(from);
                graph.AddStop(to);
                graph.AddDirected(new Connection { From = from, To = to, Vehicle = Vehicle, Line = c.Line, DurationSec = c.DurationSec });
            }

            int links = 0;
            foreach (var line in lines)
                foreach (var s in line.Segments)
                {
                    string from = names[s.From], to = names[s.To];
                    graph.AddStop(from);
                    graph.AddStop(to);
                    graph.AddDirected(new Connection { From = from, To = to, Vehicle = Vehicle, Line = line.Name, DurationSec = s.Seconds });
                    links++;
                }

            // Kalkış saatleri: graftaki iskele adlarıyla, tablonun günlerine
            var departures = Enum.GetValues<ServiceDay>().ToDictionary(day => day, _ => new Timetable());
            foreach (var line in lines.Concat(timedOld.Select(t => t.Line).Distinct()))
                foreach (var d in line.Departures ?? new List<FerryDeparture>())
                    if (names.TryGetValue(d.From, out var from) && names.TryGetValue(d.To, out var to))
                        foreach (var day in d.Days)
                            departures[day].Add(line.Name, from, to, d.Seconds);

            var added = graph.Stops.Where(s => !before.Contains(s)).Order().ToList();
            return new FerryUpdate(lines.Count, links + timedOld.Count, kept, added, renamed, departures, noDuration);
        }

        // Tarifedeki iskele adı → graftaki ad. Önce graftaki iskele (vapur bağlantısı olan durak), sonra aynı adlı durak;
        // aynı adlı raylı istasyon iskeleden uzaksa "X İskelesi"
        internal static Dictionary<string, string> PierNames(Graph graph, IEnumerable<FerryLine> lines,
            IReadOnlyList<StationPoint> piers, IReadOnlyDictionary<string, StationPoint> stations)
        {
            var oldPiers = graph.Stops.Where(s => graph.GetNeighbors(s).Any(c => c.Vehicle == Vehicle))
                .GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
            var stops = graph.Stops.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
            var located = piers.GroupBy(p => Key(p.Name)).ToDictionary(g => g.Key,
                g => new StationPoint(g.Key, Vehicle, g.Average(p => p.Lat), g.Average(p => p.Lon)));
            var stationsByKey = stations.GroupBy(kv => Key(kv.Key)).ToDictionary(g => g.Key, g => g.First());

            // Aynı iskelenin farklı yazımları ("Eyüp Sultan", "Eyüpsultan") tek ad alır
            var byKey = new Dictionary<string, string>();
            var result = new Dictionary<string, string>();
            var named = lines.SelectMany(l => l.Segments.SelectMany(s => new[] { s.From, s.To })
                .Concat((l.Departures ?? new List<FerryDeparture>()).SelectMany(d => new[] { d.From, d.To })));
            foreach (var pier in named.Distinct())
            {
                string key = Key(pier);
                if (!byKey.TryGetValue(key, out var name))
                {
                    name = oldPiers.GetValueOrDefault(key) ?? stops.GetValueOrDefault(key) ?? pier;
                    if (stationsByKey.TryGetValue(key, out var station) && located.TryGetValue(key, out var at)
                        && station.Value.MetersTo(at) > RailNetworkBuilder.SameStationMeters)
                        name = name.EndsWith(PierSuffix) ? name : name + PierSuffix;
                    byKey[key] = name;
                }
                result[pier] = name;
            }
            return result;
        }

        internal static string Key(string name) => RailNetworkBuilder.Norm(name.EndsWith(PierSuffix) ? name[..^PierSuffix.Length] : name);
    }
}
