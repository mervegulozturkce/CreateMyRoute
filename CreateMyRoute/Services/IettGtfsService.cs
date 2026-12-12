// ============================================================
// IettGtfsService.cs — İETT'nin otobüs ve metrobüs hatları (İBB Açık Veri, "İETT GTFS Verisi")
// İçindekiler:
//   - GtfsStop, GtfsRoute, GtfsData: duraklar ve hatlar (her hat yönü / çeşidi ayrı)
//   - LoadAsync: dosyaları günde bir indirir, diskte saklar; indirilemezse son indirilen kullanılır
//   - Parse: duraklar, hatlar, seferler ve sefer saatlerinden hat başına durak dizisi, ortalama sefer süresi ve tarife günleri
//   - ReadParsed, SaveParsed: okunmuş veri diskte (okunmus.json); dosyalar değişmedikçe 6 milyon satır yeniden okunmaz
//   - ReadCalendar: calendar.csv'den sefer grubunun günleri (hafta içi / cumartesi / pazar) ve tarifenin geçerlilik bitişi
//   - Coordinate, FixMojibake, TitleCase, VehicleOf, LineName: verideki bozuklukları düzelten yardımcılar
// ============================================================
// Veri seti: data.ibb.gov.tr → "İETT GTFS Verisi". Dosya adresleri her seferinde veri setinin kaydından (CKAN API) okunur.
// Sefer saatlerinde sadece ilk ve son durağın saati var; ara durakların saati yok. Bu yüzden iki durak arası süre
// = hattın resmî ortalama sefer süresi ÷ durak arası sayısı (kullanıcının kararı: gerçek veri yoksa hat ortalaması).
// Durakta bekleme için her seferin ara duraktan geçiş saati = kalkış + o seferin kendi süresi ÷ durak arası sayısı × sıra
// (GtfsTrip.PassAt).
// Verideki bozukluklar:
//   - Koordinatlar Excel'de bozulmuş: "410.191.700.005.564" → 41,0191700005564 (noktalar silinip 2 haneden sonra virgül)
//   - routes.csv'de Türkçe harfler iki kez kodlanmış: "KADIKÃ–Y" → "KADIKÖY"
//   - AVR1, AVR2, AND2Y gibi kodlar tek hat değil: İETT okul, adliye, garaj ek seferlerini bu kodlarda topluyor (AVR1'de
//     149 ayrı güzergâh). Aynı ad kalırsa graf hepsini tek otobüs sanır, ortak durakta aktarmasız geçer; bu yüzden
//     her güzergâh kendi adını alır: "AVR1 (Bakırköy Adliyesi – Mahmutbey)" (LineName)
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Code: durak tabelasındaki numara ("100031"); konumu bozuk olan durakta Lat / Lon null
    public record GtfsStop(string Id, string Code, string Name, double? Lat, double? Lon);

    // Bir hattın bir yönü / çeşidi (GTFS'te route). TripSeconds: seferlerin ilk–son durak süresinin ortalaması.
    // Days: seferi olan tarife günleri (calendar.csv); null ise bilinmiyor, her gün çalışıyor sayılır
    // Schedule: hattın seferleri (her seferin ilk duraktan kalkışı, kendi süresi, günleri); yoksa bekleme hesaplanmaz
    public record GtfsRoute(string Id, string Line, string Vehicle, List<string> StopIds, double TripSeconds, int Trips,
                            IReadOnlySet<ServiceDay>? Days = null, List<GtfsTrip>? Schedule = null)
    {
        public double SegmentSeconds => TripSeconds / (StopIds.Count - 1);

        public bool RunsOn(ServiceDay day) => Days == null || Days.Contains(day);
    }

    // Bir sefer: ilk duraktan kalkış (gece yarısından saniye, gece yarısını geçen seferde 86400'den büyük olabilir),
    // ilk–son durak süresi, tarife günleri (null: bilinmiyor, her gün)
    public record GtfsTrip(int Start, int Seconds, IReadOnlySet<ServiceDay>? Days)
    {
        // Seferin bir ara duraktan geçiş saati. Resmî veride ara durakların saati yok: seferin kendi süresi duraklar
        // arasına mesafeyle orantılı bölünür (kullanıcının kararı, Aralık 2026). fraction: o durağa kadarki pay
        // (DistanceShare.Cumulative; ilk durak 0, son durak 1). Sabah seferi kısa, akşamki uzun sürüyorsa ara duraklara da yansır.
        public int PassAt(double fraction) => Start + (int)Math.Round(Seconds * fraction);
    }

    // ValidUntil: tarifenin geçerlilik bitişi (calendar.csv end_date); bu tarihten sonra gün bilgisi eskimiş olur
    public record GtfsData(Dictionary<string, GtfsStop> Stops, List<GtfsRoute> Routes, DateTime DownloadedAt, DateTime? ValidUntil = null);

    // Diskteki okunmuş veri: okuma kodunun sürümü, kaynak dosyaların en son değişme zamanı (UTC), veri
    internal record ParsedGtfs(int Version, DateTime Source, GtfsData Data);

    internal sealed class DaysConverter : System.Text.Json.Serialization.JsonConverter<IReadOnlySet<ServiceDay>>
    {
        public override IReadOnlySet<ServiceDay>? Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            JsonSerializer.Deserialize<HashSet<ServiceDay>>(ref reader, options);

        public override void Write(Utf8JsonWriter writer, IReadOnlySet<ServiceDay> value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value.ToArray(), options);
    }

    public class IettGtfsService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<IettGtfsService> logger)
    {
        public const string HttpClientName = "IettGtfs";

        private const string DatasetUrl = "https://data.ibb.gov.tr/api/3/action/package_show?id=iett-gtfs-verisi";

        // Dosyalar bu kadar eskiyse yeniden indirilir (İETT veri setini ayda birkaç kez günceller)
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

        private static readonly string[] Files = { "stops.csv", "routes.csv", "trips.csv", "stop_times.zip", "calendar.csv" };

        private static readonly CultureInfo Tr = new("tr-TR");

        // Metrobüs hatlarının kodu: 34, 34A, 34AS, 34BZ, 34Z...
        private static readonly Regex MetrobusCode = new(@"^34[A-ZÇĞİÖŞÜ]*$", RegexOptions.Compiled);
        // İETT'nin ek sefer kodları (Avrupa / Anadolu yakası): bir kodda onlarca ayrı güzergâh var
        private static readonly Regex GenericCode = new(@"^(AVR|AND)\d*[A-ZÇĞİÖŞÜ]?$", RegexOptions.Compiled);

        // Windows-1252'de 0x80–0x9F aralığındaki karakterler (tanımsız olanlar '\0')
        private static readonly char[] Cp1252High =
            "€\0‚ƒ„…†‡ˆ‰Š‹Œ\0Ž\0\0‘’“”•–—˜™š›œ\0žŸ".ToCharArray();

        // Grafa uygulanan otobüs / metrobüs bağlantılarından, tarife gününe göre o gün seferi olmayanlar (Program.cs atar)
        public IReadOnlyDictionary<ServiceDay, HashSet<(string Line, string From, string To)>> NotRunning { get; set; } =
            new Dictionary<ServiceDay, HashSet<(string Line, string From, string To)>>();

        // Tarife günü → otobüs / metrobüs bağlantılarından geçiş saatleri (durakta bekleme için; Program.cs atar)
        public IReadOnlyDictionary<ServiceDay, Timetable> Departures { get; set; } = new Dictionary<ServiceDay, Timetable>();

        // İETT tarifesinin geçerlilik bitişi (calendar.csv)
        public DateTime? ValidUntil { get; set; }

        // Okunmuş verinin sürümü: Parse'ın sonucunu değiştiren bir düzeltme yapılınca bir artırılır, yoksa diskteki eski
        // okuma kullanılmaya devam eder (dosyalar değişmediği sürece)
        private const int ParsedVersion = 5;   // 2: AVR / AND güzergâhları ayrı hat (LineName); 5: tireli durak adları dönüşünden ya da durak listesinden

        // IReadOnlySet JSON'dan kendiliğinden okunamıyor: HashSet olarak okunur
        private static readonly JsonSerializerOptions ParsedJson = new() { Converters = { new DaysConverter() } };

        private string CacheFolder => Path.Combine(env.ContentRootPath, "App_Data", "gtfs");

        private string ParsedFile => Path.Combine(CacheFolder, "okunmus.json");

        // Güncel veri; indirilemezse diskteki son veri; o da yoksa null
        public async Task<GtfsData?> LoadAsync()
        {
            Directory.CreateDirectory(CacheFolder);
            var stamp = Files.Select(f => Path.Combine(CacheFolder, f)).All(File.Exists)
                ? Files.Min(f => File.GetLastWriteTime(Path.Combine(CacheFolder, f)))
                : (DateTime?)null;

            if (stamp == null || DateTime.Now - stamp > MaxAge)
            {
                try
                {
                    await DownloadAsync();
                    stamp = DateTime.Now;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException)
                {
                    if (stamp == null)
                    {
                        logger.LogWarning("İETT GTFS verisi indirilemedi ve diskte yok: {Reason}", e.Message);
                        return null;
                    }
                    logger.LogWarning("İETT GTFS verisi indirilemedi ({Reason}); {Date:dd.MM.yyyy HH:mm} tarihli son indirme kullanılıyor", e.Message, stamp);
                }
            }

            try
            {
                // Dosyalar son okunduğundan beri değişmediyse okunmuş veri diskten (~1 sn; dosyaları okumak ~6 sn)
                var source = Files.Max(f => File.GetLastWriteTimeUtc(Path.Combine(CacheFolder, f)));
                if (ReadParsed(source) is GtfsData parsed)
                    return parsed with { DownloadedAt = stamp!.Value };
                var data = await Task.Run(() => Parse(CacheFolder, stamp!.Value));
                SaveParsed(source, data);
                return data;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException or KeyNotFoundException or FormatException)
            {
                logger.LogWarning("İETT GTFS dosyaları okunamadı (biçim değişmiş olabilir): {Reason}", e.Message);
                return null;
            }
        }

        // Diskteki okunmuş veri; sürümü ya da kaynak dosyaların tarihi tutmuyorsa, okunamıyorsa null
        private GtfsData? ReadParsed(DateTime source)
        {
            try
            {
                if (!File.Exists(ParsedFile))
                    return null;
                using var stream = File.OpenRead(ParsedFile);
                var parsed = JsonSerializer.Deserialize<ParsedGtfs>(stream, ParsedJson);
                return parsed != null && parsed.Version == ParsedVersion && parsed.Source == source ? parsed.Data : null;
            }
            catch (Exception e) when (e is IOException or JsonException or NotSupportedException or UnauthorizedAccessException)
            {
                logger.LogWarning("Okunmuş İETT verisi diskten alınamadı, dosyalar yeniden okunacak: {Reason}", e.Message);
                return null;
            }
        }

        private void SaveParsed(DateTime source, GtfsData data)
        {
            try
            {
                using var stream = File.Create(ParsedFile);
                JsonSerializer.Serialize(stream, new ParsedGtfs(ParsedVersion, source, data), ParsedJson);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Okunmuş İETT verisi diske yazılamadı: {Reason}", e.Message);
            }
        }

        // Veri setinin kaydından dosya adreslerini bulur, hepsini indirip birlikte yerine koyar (yarım güncelleme olmasın)
        private async Task DownloadAsync()
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var dataset = JsonDocument.Parse(await client.GetStringAsync(DatasetUrl));
            var resources = dataset.RootElement.GetProperty("result").GetProperty("resources").EnumerateArray()
                .Select(r => r.GetProperty("url").GetString() ?? "")
                .ToList();

            var temp = new List<(string Temp, string Final)>();
            foreach (var file in Files)
            {
                string url = resources.FirstOrDefault(u => u.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase))
                             ?? throw new KeyNotFoundException($"İETT GTFS veri setinde {file} yok");
                string path = Path.Combine(CacheFolder, file + ".indiriliyor");
                await using (var source = await client.GetStreamAsync(url))
                await using (var target = File.Create(path))
                    await source.CopyToAsync(target);
                temp.Add((path, Path.Combine(CacheFolder, file)));
            }
            foreach (var (path, final) in temp)
                File.Move(path, final, overwrite: true);
        }

        internal static GtfsData Parse(string folder, DateTime downloadedAt)
        {
            var stops = new Dictionary<string, GtfsStop>();
            foreach (var p in ReadCsv(Path.Combine(folder, "stops.csv"), ';'))
            {
                double? lat = Coordinate(p["stop_lat"], 40.7, 41.7), lon = Coordinate(p["stop_lon"], 27.9, 30.0);
                stops[p["stop_id"]] = new GtfsStop(p["stop_id"], p["stop_code"].Trim(), TitleCase(p["stop_name"]),
                    lat != null && lon != null ? lat : null, lat != null && lon != null ? lon : null);
            }

            // route_id → hat adı. AVR / AND güzergâh adında uçlar, aynı koddaki dönüş güzergâhının adından ayrılır (LineName)
            var routeRows = ReadCsv(Path.Combine(folder, "routes.csv"), ';')
                .Select(p => (Id: p["route_id"], Code: FixMojibake(p["route_short_name"]).Trim(), Name: FixMojibake(p.GetValueOrDefault("route_long_name", ""))))
                .ToList();
            var namesByCode = routeRows.GroupBy(r => r.Code).ToDictionary(g => g.Key, g => (IReadOnlySet<string>)g.Select(r => RouteName(r.Name)).ToHashSet());
            var stopNames = stops.Values.Select(st => StopKey(st.Name)).ToHashSet();
            var lines = new Dictionary<string, string>();   // aynı route_id iki kez varsa (boş satır dahil) sonuncusu, eskisi gibi
            foreach (var r in routeRows)
                lines[r.Id] = LineName(r.Code, r.Name, namesByCode[r.Code], stopNames);

            var tripRoute = new Dictionary<string, string>();
            var tripService = new Dictionary<string, string>();
            foreach (var p in ReadCsv(Path.Combine(folder, "trips.csv"), ';'))
            {
                tripRoute[p["trip_id"]] = p["route_id"];
                tripService[p["trip_id"]] = p.GetValueOrDefault("service_id", "");
            }

            var serviceDays = ReadCalendar(Path.Combine(folder, "calendar.csv"), out var validUntil);
            var trips = ReadStopTimes(Path.Combine(folder, "stop_times.zip"), tripRoute, out var sampleStops);

            var routes = new List<GtfsRoute>();
            foreach (var group in trips.Where(t => t.Value.Seconds > 0).GroupBy(t => t.Value.RouteId))
            {
                if (!lines.TryGetValue(group.Key, out var line) || !sampleStops.TryGetValue(group.Key, out var sequence) || sequence.Count < 2)
                    continue;
                // Seferlerin tarife günleri; calendar.csv yoksa ya da seferin günü orada yoksa bilinmiyor (her gün)
                HashSet<ServiceDay>? days = null;
                if (serviceDays != null && group.All(t => serviceDays.ContainsKey(tripService[t.Key])))
                    days = group.SelectMany(t => serviceDays[tripService[t.Key]]).ToHashSet();
                var schedule = group.Select(t => new GtfsTrip(t.Value.Start, t.Value.Seconds,
                    serviceDays != null && serviceDays.TryGetValue(tripService[t.Key], out var d) ? d : null)).ToList();
                routes.Add(new GtfsRoute(group.Key, line, VehicleOf(Code(line)), sequence, group.Average(t => t.Value.Seconds), group.Count(), days, schedule));
            }
            return new GtfsData(stops, routes, downloadedAt, validUntil);
        }

        // service_id → tarife günleri. calendar.csv: "0;WEEKDAYS;1;1;1;1;1;0;0;20260316;20261231"
        // (pazartesi–cuma sütunlarından biri 1 ise hafta içi). Dosya yoksa null.
        internal static Dictionary<string, HashSet<ServiceDay>>? ReadCalendar(string path, out DateTime? validUntil)
        {
            validUntil = null;
            if (!File.Exists(path))
                return null;
            var result = new Dictionary<string, HashSet<ServiceDay>>();
            foreach (var p in ReadCsv(path, ';'))
            {
                var days = new HashSet<ServiceDay>();
                if (new[] { "monday", "tuesday", "wednesday", "thursday", "friday" }.Any(d => p.GetValueOrDefault(d) == "1"))
                    days.Add(ServiceDay.Weekday);
                if (p.GetValueOrDefault("saturday") == "1")
                    days.Add(ServiceDay.Saturday);
                if (p.GetValueOrDefault("sunday") == "1")
                    days.Add(ServiceDay.Sunday);
                result[p["service_id"].Trim()] = days;

                if (DateTime.TryParseExact(p.GetValueOrDefault("end_date", "").Trim(), "yyyyMMdd", CultureInfo.InvariantCulture,
                                           DateTimeStyles.None, out var end) && (validUntil == null || end > validUntil))
                    validUntil = end;
            }
            return result;
        }

        // Her seferin ilk ve son durak saati (süre için) ve her hattın bir seferinin durak dizisi.
        // Dosya 6 milyon satır; bütün seferlerin durak dizileri tutulmaz (aynı hattın seferleri aynı duraklardan geçiyor).
        private static Dictionary<string, Trip> ReadStopTimes(string zipPath, Dictionary<string, string> tripRoute,
                                                              out Dictionary<string, List<string>> sampleStops)
        {
            var trips = new Dictionary<string, Trip>();
            var samples = new Dictionary<string, SortedList<int, string>>();
            var sampleTrip = new Dictionary<string, string>();   // route → durak dizisi alınan sefer

            using var zip = ZipFile.OpenRead(zipPath);
            using var reader = new StreamReader(zip.Entries.OrderByDescending(e => e.Length).First().Open(), Encoding.UTF8);
            reader.ReadLine();   // başlık: trip_id,stop_id,stop_sequence,arrival_time,departure_time,timepoint
            string? row;
            while ((row = reader.ReadLine()) != null)
            {
                var c = row.Split(',');
                if (c.Length < 5 || !tripRoute.TryGetValue(c[0], out var route) || !int.TryParse(c[2], out int seq))
                    continue;

                if (!trips.TryGetValue(c[0], out var trip))
                    trips[c[0]] = trip = new Trip(route);
                trip.Add(seq, Time(c[3]) ?? Time(c[4]), Time(c[4]) ?? Time(c[3]));

                if (sampleTrip.TryAdd(route, c[0]))
                    samples[route] = new SortedList<int, string>();
                if (sampleTrip[route] == c[0])
                    samples[route][seq] = c[1];
            }
            sampleStops = samples.ToDictionary(s => s.Key, s => s.Value.Values.ToList());
            return trips;
        }

        // "13:05:00" → saniye (gece yarısını geçen seferlerde saat 24'ten büyük olabilir)
        private static int? Time(string s)
        {
            var p = s.Split(':');
            return p.Length == 3 && int.TryParse(p[0], out int h) && int.TryParse(p[1], out int m) && int.TryParse(p[2], out int sec)
                ? h * 3600 + m * 60 + sec
                : null;
        }

        // Noktalı virgülle ayrılmış, başlıklı CSV (İETT dosyalarında tırnak yok)
        private static IEnumerable<Dictionary<string, string>> ReadCsv(string path, char separator)
        {
            using var reader = new StreamReader(path, Encoding.UTF8);
            var header = (reader.ReadLine() ?? "").Split(separator).Select(h => h.Trim()).ToArray();
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var cells = line.Split(separator);
                var row = new Dictionary<string, string>();
                for (int i = 0; i < header.Length; i++)
                    row[header[i]] = i < cells.Length ? cells[i] : "";
                yield return row;
            }
        }

        // "410.191.700.005.564" → 41,0191700005564; "41.0050678" olduğu gibi; okunamazsa / İstanbul dışındaysa null
        internal static double? Coordinate(string s, double min, double max)
        {
            var m = Regex.Match(s ?? "", @"^[\d.]+");
            if (!m.Success)
                return null;
            string t = m.Value;
            string digits = t.Replace(".", "");
            if (digits.Length < 3)
                return null;
            string fixedText = t.Count(ch => ch == '.') == 1 && t.IndexOf('.') == 2 ? t : digits[..2] + "." + digits[2..];
            double value = double.Parse(fixedText, CultureInfo.InvariantCulture);
            return value >= min && value <= max ? value : null;
        }

        // UTF-8 baytları Windows-1252 sanılıp tekrar kodlanmış metni düzeltir: "KADIKÃ–Y" → "KADIKÖY". Bozuk değilse aynen döner.
        internal static string FixMojibake(string s)
        {
            if (!s.Any(ch => ch is 'Ã' or 'Ä' or 'Å'))
                return s;
            var bytes = new List<byte>();
            foreach (char ch in s)
            {
                int i = Array.IndexOf(Cp1252High, ch);
                if (i >= 0)
                    bytes.Add((byte)(0x80 + i));
                else if (ch < 256)
                    bytes.Add((byte)ch);
                else
                    bytes.AddRange(Encoding.UTF8.GetBytes(ch.ToString()));
            }
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        // "RIFAT ILGAZ CADDESİ" → "Rıfat Ilgaz Caddesi"
        internal static string TitleCase(string s) =>
            Tr.TextInfo.ToTitleCase(Regex.Replace(s, @"\s+", " ").Trim().ToLower(Tr));

        // AVR / AND ek sefer kodlarında hat adı güzergâhın iki ucuyla: "AVR1" + "BAKIRKÖY ADLİYESİ - MAHMUTBEY" →
        // "AVR1 (Bakırköy Adliyesi – Mahmutbey)"; uçlar alfabetik sırada, gidiş ve dönüş aynı hat. Uç adında tire olabilir
        // ("GÖNÜL SOK - ŞEHİT BAYRAM AKSU" tek durak): ad, aynı koddaki dönüşünün adı ("Y - X") bulunan yerden ikiye
        // ayrılır (siblings: aynı koddaki güzergâh adları, RouteName ile). Dönüşü yoksa İETT'nin durak adlarından (stopNames,
        // StopKey ile): önce iki parçası da durak olan bölme, yoksa tireli parçası durak olan. İkisi de yoksa ad olduğu gibi.
        // Diğer kodlar aynen
        internal static string LineName(string code, string longName, IReadOnlySet<string>? siblings = null, IReadOnlySet<string>? stopNames = null)
        {
            if (!GenericCode.IsMatch(code))
                return code;
            var parts = Regex.Split(longName, @"\s+-\s+").Select(TitleCase).Where(p => p.Length > 0).ToList();
            if (parts.Count == 0)
                return code;
            List<string>? ends = parts.Count == 2 ? parts : null;
            for (int k = 1; ends == null && k < parts.Count; k++)
            {
                string x = string.Join(" - ", parts.Take(k)), y = string.Join(" - ", parts.Skip(k));
                if (siblings != null && siblings.Contains($"{y} - {x}"))
                    ends = new List<string> { x, y };
            }
            if (ends == null && stopNames != null)
            {
                var splits = Enumerable.Range(1, parts.Count - 1)
                    .Select(k => (X: string.Join(" - ", parts.Take(k)), Y: string.Join(" - ", parts.Skip(k)), K: k)).ToList();
                var found = splits.FirstOrDefault(sp => stopNames.Contains(StopKey(sp.X)) && stopNames.Contains(StopKey(sp.Y)));
                if (found.X == null)
                    found = splits.FirstOrDefault(sp => sp.K > 1 ? stopNames.Contains(StopKey(sp.X)) : sp.K < parts.Count - 1 && stopNames.Contains(StopKey(sp.Y)));
                if (found.X != null)
                    ends = new List<string> { found.X, found.Y };
            }
            if (ends == null)
                return $"{code} ({string.Join(" - ", parts)})";
            return $"{code} ({string.Join(" – ", ends.Order(StringComparer.Create(Tr, false)))})";
        }

        // Durak adının karşılaştırma biçimi: tire çevresindeki boşluk ve büyük / küçük harf farkı yok
        // ("GÖNÜL SOK-ŞEHİT BAYRAM AKSU" = "Gönül Sok - Şehit Bayram Aksu")
        internal static string StopKey(string name) => Regex.Replace(TitleCase(name), @"\s*-\s*", "-");

        // Güzergâh adının karşılaştırma biçimi: "GÖNÜL SOK  -  ŞEHİT BAYRAM AKSU" → "Gönül Sok - Şehit Bayram Aksu"
        internal static string RouteName(string longName) =>
            string.Join(" - ", Regex.Split(longName, @"\s+-\s+").Select(TitleCase).Where(p => p.Length > 0));

        // Hat adının kodu: "AVR1 (Bakırköy Adliyesi – Mahmutbey)" → "AVR1"
        internal static string Code(string line) => line.Split(" (", 2)[0];

        internal static string VehicleOf(string line) => MetrobusCode.IsMatch(line) ? "Metrobüs" : "Otobüs";

        // Bir seferin en küçük ve en büyük sıradaki durak saatleri
        private class Trip(string routeId)
        {
            private int _firstSeq = int.MaxValue, _lastSeq = int.MinValue;
            private int? _first, _last;

            public string RouteId { get; } = routeId;
            public int Seconds => _first != null && _last != null ? _last.Value - _first.Value : 0;
            public int Start => _first ?? 0;   // ilk duraktan kalkış

            public void Add(int seq, int? arrival, int? departure)
            {
                if (seq < _firstSeq) { _firstSeq = seq; _first = departure; }
                if (seq > _lastSeq) { _lastSeq = seq; _last = arrival; }
            }
        }
    }
}
