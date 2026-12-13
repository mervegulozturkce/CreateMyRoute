// ============================================================
// Program.cs — uygulamanın başlangıcı
// İçindekiler:
//   - Servislerin kaydı: graf, Trie, StopIndex, planlayıcılar, favoriler, gezi yerleri, semtler
//   - Canlı veri servisleri: Metro İstanbul (hatlar ve sefer durumu), İBB istasyon konumları, Şehir Hatları, İETT, İBB trafik, İBB ücret tarifeleri,
//     Şehir Hatları tarifesi, Diyanet resmî tatilleri, İBB iskele konumları, İBB minibüs / taksi dolmuş hatları, OpenRouteService (yürüme ve minibüs / dolmuş süreleri), yapay zekâ
//   - Açılışta grafın yüklenmesi, İETT duyurularının arka planda okunması ve web uygulamasının ayarları
// ============================================================
// bu uygulamada iki sıralama algoritması =>merge sort-quick sort
// arama algoritması => binary search var
//BFS - dijkstra var
//Trie de var


//kodu çalıştırınca çalışan ilk sayfa
using CreateMyRoute.Algorithms;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();

builder.Services.AddDistributedMemoryCache(); // Session için gerekli (arama geçmişi orada tutulur)
builder.Services.AddSession();

// Graf uygulama açılırken bir kez yüklenir, tüm istekler aynı grafı kullanır.
// Raylı hatlar (metro, tramvay, füniküler, teleferik) o anda resmî kaynaklardan okunur: istasyonlar ve sefer süreleri
// Metro İstanbul'un hat sayfalarından, istasyon konumları İBB Açık Veri'den. Okunamazsa CSV'deki hatlar kalır.
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    var timer = new StartupTimer();   // açılışın adım adım süresi (log'a tek satır)

    // Birbirini beklemeyen okumalar (internet ve disk) en başta birlikte başlar (diskten okuyanlar Task.Run ile: okumanın
    // senkron başı açılışı bekletmesin); graf yine aşağıdaki sırayla kurulur,
    // sonuç sırayla okumakla aynı. Her adım kendi verisini kullanmadan önce bekler.
    var lines = sp.GetRequiredService<MetroLinesService>().LoadAsync();
    var points = sp.GetRequiredService<RailStationsService>().LoadAsync();
    var piersLoading = sp.GetRequiredService<PierService>().LoadAsync();
    var timetableLoading = Task.Run(() => sp.GetRequiredService<FerryTimetableService>().LoadAsync());
    var holidaysLoading = sp.GetRequiredService<HolidayService>().GetAsync();
    var gtfsLoading = Task.Run(() => sp.GetRequiredService<IettGtfsService>().LoadAsync());
    var minibusLoading = Task.Run(() => sp.GetRequiredService<MinibusService>().LoadAsync());
    var ors = sp.GetRequiredService<OrsMatrixService>();
    ors.Preload(OrsMatrixService.Walking);   // 50 MB'ı aşan yürüme önbelleği
    ors.Preload(OrsMatrixService.Driving);

    var graph = CsvLoader.LoadGraph(Path.Combine(env.ContentRootPath, "Data"));
    timer.Mark("CSV");
    Task.WaitAll(lines, points);   // Trie ve StopIndex bu graftan kurulduğu için hatlar önce uygulanmalı
    timer.Mark("raylı indirme");
    // M11: istasyonlar İBB'den, süreler bakanlığın açıkladığı bölüm sürelerinden (TCDD verisi canlı okunamıyor)
    var railLines = lines.Result.Select(StatedTripTimes.WithStatedService).ToList();   // F4: saat ve sıklık Metro İstanbul duyurusundan
    var m11 = StatedTripTimes.M11(points.Result);
    if (m11 != null)
        railLines.Add(StatedTripTimes.WithStatedService(m11));   // saat ve sıklık İstanbul Havalimanı sitesinden (resmî değil)
    else if (points.Result.Count > 0)
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("Graf")
            .LogWarning("İBB'deki M11 istasyonları listemizle tutmuyor (yeni istasyon açılmış olabilir); M11 CSV'den");
    var rail = RailNetworkBuilder.Apply(graph, railLines, points.Result);
    timer.Mark("raylı uygulama");
    StatedTripTimes.Apply(graph, rail.Locations);   // Marmaray: bakanlığın açıkladığı 108 dk, durak aralarına mesafeyle orantılı (canlı kaynağı yok)

    var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Graf");
    if (rail.Lines.Count == 0)
        log.LogWarning("Raylı hatlar resmî kaynaklardan okunamadı (Metro İstanbul: {Lines} hat, İBB: {Points} istasyon); CSV'deki hatlar kullanılıyor",
            lines.Result.Count, points.Result.Count);
    else
    {
        log.LogInformation("Raylı hatlar Metro İstanbul'dan güncellendi: {Lines} ({New} yeni durak)",
            string.Join(", ", rail.Lines.Select(l => l.Code)), rail.NewStops.Count);
        if (rail.Unlocated.Count > 0)
            log.LogInformation("İBB verisinde konumu bulunamayan, sadece adla eşleşen istasyonlar: {Stations}", string.Join(", ", rail.Unlocated));
        var noService = rail.Lines.Where(l => l.Service == null).Select(l => l.Code).ToList();
        log.LogInformation("Raylıda durakta bekleme sefer sıklığından: {Lines}; sayfasında işletme saati / sıklık olmayan (bekleme bilinmiyor): {Missing}",
            string.Join(", ", rail.Lines.Where(l => l.Service != null).Select(l => $"{l.Code} {l.Service!.HeadwayText}")),
            noService.Count > 0 ? string.Join(", ", noService) : "yok");
    }
    var metroLines = sp.GetRequiredService<MetroLinesService>();
    metroLines.Departures = rail.Departures;
    metroLines.Services = rail.Lines.Where(l => l.Service != null).ToDictionary(l => l.Code, l => l.Service!);
    // F2: CSV'deki hat (Metro İstanbul'da yok); bekleme duyurulan sıklıktan (Time Out / Moovit, resmî değil)
    if (StatedTripTimes.CsvLine(graph, "F2") is MetroLine f2)
    {
        foreach (var day in Enum.GetValues<ServiceDay>())
            rail.Departures.TryAdd(day, new Timetable());
        RailNetworkBuilder.AddTrains(rail.Departures, f2, f2.Stations);
        metroLines.Services = new Dictionary<string, MetroService>(metroLines.Services) { ["F2"] = f2.Service! };
    }

    // Vapur: Şehir Hatları'nın resmî tarifesi (günde bir). Tarifede süresi olmayan eski hatlar eski süresiyle kalır
    // (ekranda "doğrulanmadı"); aynı adlı raylı istasyondan uzak iskele "X İskelesi" adını alır.
    var pierPoints = piersLoading.GetAwaiter().GetResult();
    var ferryTimetable = sp.GetRequiredService<FerryTimetableService>();
    var timetable = timetableLoading.GetAwaiter().GetResult();
    timer.Mark("vapur okuma");
    var ferry = timetable == null ? FerryUpdate.None : FerryNetworkBuilder.Apply(graph, timetable, pierPoints, rail.Locations);
    ferryTimetable.Unverified = ferry.Kept.ToHashSet();
    ferryTimetable.Departures = ferry.Departures;
    if (ferry.Lines == 0)
        log.LogWarning("Şehir Hatları tarifesi okunamadı; elle yazılmış vapur hatları kullanılıyor");
    else
    {
        log.LogInformation("Vapur: Şehir Hatları tarifesinden {Lines} hat, {Links} iskele arası bağlantı; yeni iskeleler: {New}",
            ferry.Lines, ferry.Links, ferry.NewPiers.Count > 0 ? string.Join(", ", ferry.NewPiers) : "yok");
        if (ferry.Kept.Count > 0)
            log.LogInformation("Tarifede süresi olmayan, eski süresiyle bırakılan vapur hatları: {Lines}", string.Join(", ", ferry.Kept));
        if (ferry.NoDuration is { Count: > 0 })
            log.LogInformation("Kalkış saatleri olan ama süresi hiç bilinmediği için eklenmeyen iki iskeleli vapur hatları: {Lines}",
                string.Join(", ", ferry.NoDuration));
        if (ferry.Renamed.Count > 0)
            log.LogInformation("Aynı adlı istasyondan uzak olduğu için ayrı durak olan iskeleler: {Piers}", string.Join(", ", ferry.Renamed));
        // Bugünün tarife günü: tam gün resmî tatil pazar sayılır (Diyanet'in resmî tatil listesi)
        var holidays = holidaysLoading.GetAwaiter().GetResult();
        var ferryDay = ServiceCalendar.Ferry(DateTime.Today, holidays);
        var notToday = timetable!.NotRunningOn(ferryDay.Day);
        if (notToday.Count > 0)
            log.LogInformation("Tarifeye göre bugün ({Day}) çalışmayan vapur hatları: {Lines}",
                ferryDay.Holiday ?? ferryDay.Day.ToString(), string.Join(", ", notToday));
    }

    timer.Mark("vapur uygulama");
    // İskeleler: konumları İBB'den (Şehir Hatları iskeleleri). Raylı istasyonla aynı adlıysa istasyonun konumu kalır.
    // Otobüs / minibüs durağı iskeleyle ada göre değil konuma göre birleşsin diye otobüslerden önce bilinmeli.
    var piers = PierService.Locate(graph, pierPoints);
    var stationsAndPiers = new Dictionary<string, StationPoint>(rail.Locations);
    foreach (var (name, at) in piers)
        if (!stationsAndPiers.TryAdd(name, at) && stationsAndPiers[name].MetersTo(at) > RailNetworkBuilder.SameStationMeters)
            log.LogWarning("{Stop}: iskele aynı adlı istasyondan {Meters:0} m uzakta ama grafta aynı durak (aktarma süresiz)",
                name, stationsAndPiers[name].MetersTo(at));
    var unlocatedPiers = PierService.PierStops(graph).Where(s => !piers.ContainsKey(s)).ToList();
    log.LogInformation("İskele konumları İBB'den: {Count} iskele{Missing}", piers.Count,
        unlocatedPiers.Count > 0 ? $"; listede olmayan (konumsuz): {string.Join(", ", unlocatedPiers)}" : "");

    // Otobüs ve metrobüs: İETT GTFS (günde bir indirilir, diskte saklanır)
    var gtfs = gtfsLoading.GetAwaiter().GetResult();
    timer.Mark("İETT okuma");
    var bus = gtfs == null ? BusUpdate.None : BusNetworkBuilder.Apply(graph, gtfs, stationsAndPiers);
    if (bus.Lines == 0)
        log.LogWarning("İETT hatları okunamadı; CSV'deki otobüs hatları kullanılıyor");
    else
    {
        log.LogInformation("İETT hatları {Date:dd.MM.yyyy} verisinden: {Lines} hat yönü, {Stops} durak; otobüs durak arası ortalaması {Avg:0} sn",
            gtfs!.DownloadedAt, bus.Lines, bus.Stops, bus.AverageSegmentSeconds);
        log.LogInformation("Tarife gününe göre seferi olmayan otobüs bağlantıları: hafta içi {Weekday}, cumartesi {Saturday}, pazar {Sunday}",
            bus.NotRunning[ServiceDay.Weekday].Count / 2, bus.NotRunning[ServiceDay.Saturday].Count / 2, bus.NotRunning[ServiceDay.Sunday].Count / 2);
        log.LogInformation("Durakta bekleme için sefer geçiş saatleri: otobüs hafta içi {Weekday}, cumartesi {Saturday}, pazar {Sunday}; vapur hafta içi {FerryWeekday}",
            bus.Departures[ServiceDay.Weekday].Count, bus.Departures[ServiceDay.Saturday].Count, bus.Departures[ServiceDay.Sunday].Count,
            ferry.Departures.GetValueOrDefault(ServiceDay.Weekday)?.Count ?? 0);
        if (gtfs.ValidUntil < DateTime.Today)
            log.LogWarning("İETT tarifesinin geçerliliği {Date:dd.MM.yyyy} tarihinde bitmiş; İETT yenisini yayımlayana kadar hatların günleri eski tarifeden",
                gtfs.ValidUntil);
    }
    timer.Mark("İETT uygulama");
    var iettGtfs = sp.GetRequiredService<IettGtfsService>();
    iettGtfs.NotRunning = bus.NotRunning;
    iettGtfs.Departures = bus.Departures;
    iettGtfs.ValidUntil = gtfs?.ValidUntil;

    // Eski veriden kalıp bağlantısı kalmayan duraklar silinir (aramada çıkmasın); gezi yeri / semt kaydı
    // bunlardan birini gösteriyorsa silinmez, uyarı yazılır (yerler.csv / semtler.csv düzeltilmeli)
    var referenced = sp.GetRequiredService<PlaceStore>().All.Select(p => p.Stop)
        .Concat(sp.GetRequiredService<AreaStore>().All.Select(a => a.Stop))
        .ToHashSet();
    int removed = bus.Orphans.Count(stop => !referenced.Contains(stop) && graph.RemoveStop(stop));
    if (removed > 0)
        log.LogInformation("İETT'de olmayan {Count} eski durak silindi", removed);

    // Konumu bilinen duraklar (graftaki adıyla): raylı istasyonlar ve İETT durakları
    var known = stationsAndPiers.Select(kv => kv.Value with { Name = kv.Key, Line = "" })
        .Concat(bus.Locations.Values)
        .GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());

    // Minibüs ve taksi dolmuş: hatlar ve duraklar İBB'den (günde bir); resmî süre yok, süre OpenRouteService'in araç süresi
    // (kullanıcının kararı). Eski, elle yazılmış minibüs / dolmuş bağlantıları her durumda kaldırılır (süreleri yanlıştı).
    var minibusData = minibusLoading.GetAwaiter().GetResult();
    timer.Mark("minibüs okuma");
    var minibusPlan = minibusData == null ? MinibusPlan.None : MinibusNetworkBuilder.Plan(graph, minibusData, known);
    var driveTimes = ors.GetAsync(OrsMatrixService.Driving, minibusPlan.Segments.Select(s => (s.From, s.To)).Distinct().ToList())
        .GetAwaiter().GetResult();
    var minibus = MinibusNetworkBuilder.Apply(graph, minibusPlan, driveTimes);
    timer.Mark("minibüs uygulama");
    log.LogInformation("Minibüs / dolmuş: {Lines} hat, {Links} durak arası bağlantı (İBB güzergâhı, ORS araç süresi); süresi alınamayan {Missing} parça; ORS süresi gerçekçi olmadığı için (≤ 2 sn) eklenmeyen {Implausible} parça",
        minibus.Lines, minibus.Links, minibus.Missing, minibus.Implausible);
    if (minibusPlan.Empty.Count > 0)
        log.LogInformation("Güzergâhında durak bulunamayan minibüs / dolmuş hatları: {Lines}", string.Join(", ", minibusPlan.Empty));
    foreach (var (name, at) in minibusPlan.Locations)
        known.TryAdd(name, at);

    // Yürüme: konumu bilinen yakın durak çiftleri arasındaki gerçek yaya yolu süresi (OpenRouteService), en fazla 10 dk.
    // Sonuçlar diskte saklanır; ilk açılışta birkaç dakika sürer, sonra sadece yeni / eskimiş çiftler sorulur.
    var stopLocations = known.Where(kv => graph.HasStop(kv.Key)).ToDictionary();
    var candidates = WalkingNetworkBuilder.Candidates(stopLocations);
    // İstasyon içi aktarma: aynı adlı (birleştirilmiş) istasyonda hatların İBB noktaları arası yaya yolu (aynı sorguda sorulur)
    var transferPairs = RailNetworkBuilder.TransferPairs(rail.Platforms ?? new());
    timer.Mark("yürüme adayları");
    var walkTimes = ors.GetAsync(OrsMatrixService.Walking,
        candidates.Concat(transferPairs.Select(p => (p.From, p.To))).Distinct().ToList()).GetAwaiter().GetResult();
    var stationWalks = new Dictionary<(string Stop, string FromLine, string ToLine), int>();
    var unknownWalks = new HashSet<(string Stop, string FromLine, string ToLine)>();
    foreach (var p in transferPairs)
    {
        var key = (p.Stop, p.FromLine, p.ToLine);
        // ORS istasyonun içini bilmez: yol kuş uçuşunun MaxTransferDetour katından uzunsa rayın etrafından dolaşmıştır
        if (walkTimes.GetValueOrDefault((p.From, p.To)) is { Seconds: double sec } w && !w.IsImplausible(p.From, p.To)
            && (w.Meters ?? sec * 5 / 3.6) <= RailNetworkBuilder.MaxTransferDetour * Math.Max(p.From.MetersTo(p.To), RailNetworkBuilder.MinTransferMeters))
            stationWalks[key] = (int)Math.Ceiling(WalkingNetworkBuilder.Seconds(w, sec));
        else
            unknownWalks.Add(key);
    }
    metroLines.StationWalks = stationWalks;
    metroLines.UnknownStationWalks = unknownWalks;
    log.LogInformation("İstasyon içi aktarma yürüyüşü: {Known}/{Pairs} hat çiftinin süresi biliniyor (ORS yolu güvenilmeyen: {Unknown}); en uzun: {Longest}",
        stationWalks.Count, transferPairs.Count,
        string.Join(", ", unknownWalks.Where(k => string.CompareOrdinal(k.FromLine, k.ToLine) < 0).Select(k => $"{k.Stop} {k.FromLine}↔{k.ToLine}")),
        string.Join(", ", stationWalks.OrderByDescending(kv => kv.Value).Take(5).Select(kv => $"{kv.Key.Stop} {kv.Key.FromLine}→{kv.Key.ToLine} {kv.Value} sn")));
    timer.Mark("yürüme süreleri");
    var walk = WalkingNetworkBuilder.Apply(graph, walkTimes);
    timer.Mark("yürüme uygulama");
    log.LogInformation("Yürüme bağlantıları: {Links} (en fazla {Max} dk; {Known}/{Candidates} durak çiftinin süresi biliniyor; ORS süresi gerçekçi olmadığı için (≤ 2 sn) eklenmeyen {Implausible})",
        walk.Links, WalkingNetworkBuilder.MaxWalkSeconds / 60, walkTimes.Count, candidates.Count, walk.Implausible);
    if (walk.Removed.Count > 0)
        log.LogInformation("Elle yazılmış yürüme bağlantılarından yerine ORS süresi gelmeyenler (konum yok ya da 10 dk'dan uzun): {Links}",
            string.Join(", ", walk.Removed));

    // Elle yazılmış yürüme bağlantısından başka bağlantısı olmayan eski duraklar da silinir (aramada çıkmasın)
    int unlinked = graph.Stops.Where(stop => !referenced.Contains(stop)).ToList().Count(graph.RemoveStop);
    if (unlinked > 0)
        log.LogInformation("Bağlantısı kalmayan {Count} eski durak silindi", unlinked);

    // Gezi yeri / semt kaydının durağına hiçbir bağlantı kalmadıysa o yere rota bulunamaz: kayıt düzeltilmeli
    var broken = referenced.Where(stop => graph.GetNeighbors(stop).Count == 0).Order().ToList();
    if (broken.Count > 0)
        log.LogWarning("Gezi yeri / semt kayıtlarının durağı grafta bağlantısız: {Stops}", string.Join(", ", broken));

    // Durak konumları (A* tahmini): son grafta kalan duraklar
    var locations = known.Where(kv => graph.HasStop(kv.Key)).ToDictionary(kv => kv.Key, kv => (kv.Value.Lat, kv.Value.Lon));
    // Sınırdan hızlı görünen bağlantılara süre (kullanıcının kararı): minibüs / dolmuş 15, yürüme 4 km/sa'i aşamaz;
    // otobüs / metrobüs 100 km/sa'i aşarsa o aracın ortalamasıyla (SpeedLimits)
    foreach (var fix in SpeedLimits.Apply(graph, locations))
        log.LogInformation("{Vehicle}: {Fixed} bağlantı {Max} km/sa'ten hızlıydı; süresi {Average:0.0} km/sa ile verildi, ekranda tahmini",
            fix.Vehicle, fix.Fixed, fix.LimitKmh, fix.AverageKmh);
    timer.Mark("silme + hız sınırları");
    sp.GetRequiredService<StopLocations>().All = locations;
    // Her bağlantının bütün tarife günlerindeki en kısa sefer süresi: A* tahmini her aramada tarifeye sormasın
    // (tablolar ve bağlantılar birbirinden bağımsız: paralel; her bağlantıya yalnızca kendi değeri yazılır)
    var tables = iettGtfs.Departures.Values.Concat(ferryTimetable.Departures.Values).Concat(metroLines.Departures.Values).ToList();
    Parallel.ForEach(tables, t => t.Prepare());
    Parallel.ForEach(graph.Stops.SelectMany(graph.GetNeighbors).ToList(), c =>
        c.MinRideSec = tables.Select(t => t.MinRide(c.Line, c.From, c.To)).Where(r => r > 0).DefaultIfEmpty(0).Min());
    timer.Mark("en kısa seferler");
    var bound = LowerBound.Build(graph, locations);
    log.LogInformation("A*: {Located}/{Stops} durağın konumu biliniyor; en yüksek hız {Speed:0} km/sa ({Line} {From} → {To})",
        locations.Count, graph.Stops.Count(), bound.MaxMetersPerSecond * 3.6, bound.Fastest?.Line, bound.Fastest?.From, bound.Fastest?.To);

    // Benchmark ölçümleri gerçek grafta yapılsın diye son graf diske yazılır (App_Data git'e gitmez)
    try
    {
        CsvLoader.SaveSnapshot(graph, Path.Combine(env.ContentRootPath, "App_Data", "graf"), locations);
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        log.LogWarning("Grafın kopyası diske yazılamadı: {Reason}", e.Message);
    }
    timer.Mark("A* + diske yazma");
    log.LogInformation("Graf {Total} ms'de kuruldu: {Steps}", timer.TotalMs, timer.Summary);
    return graph;
});

// Metro İstanbul hat sayfaları (istasyonlar, sefer süresi) ve İBB istasyon konumları: sadece açılışta, 15 sn
builder.Services.AddHttpClient(MetroLinesService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(15);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<MetroLinesService>();
builder.Services.AddHttpClient(RailStationsService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(15);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<RailStationsService>();

// İETT GTFS dosyaları (~25 MB) günde bir indirilir: 2 dk
builder.Services.AddHttpClient(IettGtfsService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromMinutes(2);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<IettGtfsService>();

// Şehir Hatları tarifesi (hat sayfaları, saniyede bir sayfa): günde bir
builder.Services.AddHttpClient(FerryTimetableService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0 (ders projesi)");
});
builder.Services.AddSingleton<FerryTimetableService>();

// Resmî tatiller (Diyanet İşleri Başkanlığı): tam gün resmî tatilde vapur pazar tarifesiyle sayılır
builder.Services.AddHttpClient(HolidayService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0 (ders projesi)");
});
builder.Services.AddSingleton<HolidayService>();

// İBB deniz ulaşım iskele konumları (GeoJSON): günde bir
builder.Services.AddHttpClient(PierService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(30);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<PierService>();

// İBB minibüs / taksi dolmuş hatları ve durakları (~9 MB): günde bir, 2 dk
builder.Services.AddHttpClient(MinibusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromMinutes(2);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<MinibusService>();

// OpenRouteService matrisi (yaya ve araç süreleri): sorgu başına 3500 süre, büyük sorgular birkaç saniye sürebilir
builder.Services.AddHttpClient(OrsMatrixService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(60);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0 (ders projesi)");
    c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddSingleton<OrsMatrixService>();
builder.Services.AddSingleton<CarRouteService>();   // arabayla yol (ORS directions, aynı HTTP istemcisi)

// Durak adı otomatik tamamlama için Trie, graftaki duraklardan bir kez kurulur
builder.Services.AddSingleton(sp =>
{
    var trie = new Trie();
    foreach (var stop in sp.GetRequiredService<Graph>().Stops)
        trie.Insert(stop);
    foreach (var place in sp.GetRequiredService<PlaceStore>().All)
        trie.Insert(place.Name);       // gezi yerleri: "Ayasofya"
    foreach (var (name, _) in sp.GetRequiredService<AreaStore>().All)
        trie.Insert(name);             // bölgeler: "Talatpaşa"
    return trie;
});

// Durak adlarının sıralı listesi (quick sort + binary search) ve rota planlayıcı
builder.Services.AddSingleton<StopIndex>();
builder.Services.AddSingleton<StopLocations>();
builder.Services.AddSingleton<PointAccessService>();   // adres / koordinattan yakın duraklara yürüme
builder.Services.AddSingleton<RoutePlanner>();

// Favori rotalar Data/favoriler.json dosyasında saklanır
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return new FavoriteStore(Path.Combine(env.ContentRootPath, "Data", "favoriler.json"));
});

// Gezilecek yerler (Data/yerler.csv) ve gezi planlayıcı
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return new PlaceStore(Path.Combine(env.ContentRootPath, "Data", "yerler.csv"),
                          Path.Combine(env.ContentRootPath, "Data", "acilis-saatleri.tsv"));
});

// İlçe / semt / mahalle adları → en yakın durak (Data/semtler.csv)
builder.Services.AddSingleton(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    return new AreaStore(Path.Combine(env.ContentRootPath, "Data", "semtler.csv"));
});

builder.Services.AddSingleton<TourPlanner>();

// Metro İstanbul'un resmî sefer durumu (kapalı hatlar rotalarda kullanılmaz); site yavaşsa en fazla 5 sn beklenir
builder.Services.AddHttpClient(MetroStatusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<MetroStatusService>();

// Şehir Hatları'nın bugünkü duyuruları (iptal edilen vapur hatları, saatli iptalde o saatler arasında, rotalarda kullanılmaz).
// Önce liste, sonra duyurular okunduğu için (iki adım) süre metrodan uzun: 10 sn
builder.Services.AddHttpClient(FerryStatusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<FerryStatusService>();

// İETT'nin bugünkü duyuruları (otobüs / metrobüs: çalışmayan hat, kapalı hat parçası, uğranmayan durak).
// Liste + duyuru sayfaları okunduğu için 10 sn
builder.Services.AddHttpClient(IettStatusService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0");
});
builder.Services.AddSingleton<IettStatusService>();

// İBB'nin canlı trafik indeksi (otobüs, minibüs, dolmuş süreleri trafiğe göre uzar)
builder.Services.AddHttpClient(TrafficService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
    c.DefaultRequestHeaders.Accept.ParseAdd("application/json");   // istenmezse servis XML döndürüyor
});
builder.Services.AddSingleton<TrafficService>();

// Hava durumu (Open-Meteo, anahtarsız)
builder.Services.AddHttpClient(WeatherService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0 (ders projesi)");
});
builder.Services.AddSingleton<WeatherService>();

// Ücret tarifeleri (İBB PDF'leri): açılışta diskteki son tarife, arka planda günde bir kez İBB'den yenisi
builder.Services.AddHttpClient(TariffService.HttpClientName, c =>
{
    c.Timeout = TimeSpan.FromSeconds(60);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("CreateMyRoute/1.0 (ders projesi)");
});
builder.Services.AddSingleton<TariffService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<TariffService>());

// Listede ve adres aramasında olmayan yerin konumunu AI'a sorar (key yoksa devre dışı)
builder.Services.AddHttpClient(AiPlaceLocator.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<AiPlaceLocator>();

var app = builder.Build();

// Graf açılışta yüklensin: CSV'de hata varsa uygulama ilk istekte değil, hemen başlarken hata versin
var graph = app.Services.GetRequiredService<Graph>();
Console.WriteLine($"Graf yüklendi: {graph.StopCount} durak, {graph.ConnectionCount} bağlantı");
Console.WriteLine(app.Services.GetRequiredService<AiPlaceLocator>().IsEnabled
    ? "Yapay zekâ ile yer konumu bulma açık"
    : "Yapay zekâ kapalı (User Secrets'ta Gemini:ApiKey1 yok), sadece kendi listemiz kullanılıyor");

// Canlı veriler (İETT duyuruları, Metro İstanbul / Şehir Hatları durumu, trafik, tatiller) ilk arama beklemesin diye
// site açılırken arka planda okunmaya başlar
_ = app.Services.GetRequiredService<IettStatusService>().GetAsync();
_ = app.Services.GetRequiredService<MetroStatusService>().GetAsync();
_ = app.Services.GetRequiredService<FerryStatusService>().GetAsync();
_ = app.Services.GetRequiredService<TrafficService>().GetAsync();
_ = app.Services.GetRequiredService<TrafficService>().GetProfileAsync();
_ = app.Services.GetRequiredService<HolidayService>().GetAsync();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseSession();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
