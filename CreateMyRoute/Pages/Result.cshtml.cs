// ============================================================
// Result.cshtml.cs — ResultModel: sonuç sayfası (rotalar, gezi, duyurular, trafik)
// İçindekiler:
//   - OnGetAsync: rotaları, gezi yeri önerilerini ve gezi rotasını hesaplar
//   - OnPostUndo / OnPostRedo: arama geçmişinde geri al / yinele
//   - OnPostSaveAsync: rotayı favorilere ekler
//   - OnPostSaveTourAsync: gezi rotasını (seçilen yerlerle) favorilere ekler
//   - BuildTour: seçilen yerlere uğrayan gezi rotası (her parça seçilen ölçüte göre)
//   - LoadStatusAsync: Metro İstanbul, Şehir Hatları, İETT ve İBB trafik verisini alır; durakta bekleme için sefer saatleri
//   - PrepareAsync: başlangıç / varışı durağa ya da adres / koordinat noktasına çevirir, aramanın grafını kurar
//   - Network: bugünün tarifesi, kapanışlar ve trafik uygulanmış graf
//   - AddPointsAsync: adres / koordinat noktası ve yakın duraklara yürüme bağlantıları (graf kopyasına)
//   - FareOf / TourFareOf: toplu taşımayla kaç TL (İstanbulkart tam)
//   - TaxiFareOf / TourTaxiFareOf: taksiyle gidilirse ücret aralığı (gezide her yer arası ayrı taksi)
//   - Fares / TariffDocs / TariffProblems: İBB'den okunan ücret tarifeleri, geçerlilik tarihleri, okunamayanlar
//   - MapJson / TourMapJson / CarMapJson: rotayı, geziyi ve arabayla yolu haritada çizmek için veri (durak ve adres konumlarıyla)
//   - DirectRoute / CandidatesMapJson: öneri haritası (uğramadan giden rota + önerilen yerler)
//   - LoadHistory / SaveHistory: arama geçmişini oturumda saklar
// ============================================================
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CreateMyRoute.Pages
{
    public class ResultModel(
        RoutePlanner planner,
        TourPlanner tourPlanner,
        StopIndex stops,
        PlaceStore places,
        FavoriteStore favorites,
        Graph graph,
        MetroStatusService metroStatus,
        FerryStatusService ferryStatus,
        FerryTimetableService ferryTimetable,
        IettStatusService iettStatus,
        IettGtfsService iettGtfs,
        MetroLinesService metroLines,
        HolidayService holidayService,
        TrafficService trafficService,
        PointAccessService pointAccess,
        StopLocations stopLocations,
        CarRouteService carRoutes,
        WeatherService weather,
        TariffService tariffs) : PageModel
    {
        private const string HistoryKey = "SearchHistory";

        [BindProperty(SupportsGet = true)]
        public string From { get; set; } = "";

        [BindProperty(SupportsGet = true)]
        public string To { get; set; } = "";

        [BindProperty(SupportsGet = true)]
        public RouteCriterion Criterion { get; set; } = RouteCriterion.Fastest;

        // Gezmek istenen kategoriler ve işaretlenen yerler (adresteki tekrar eden parametreler)
        [BindProperty(SupportsGet = true)]
        public List<string> Categories { get; set; } = new();

        [BindProperty(SupportsGet = true)]
        public List<string> Places { get; set; } = new();

        // İsteğe bağlı yola çıkış saati (adreste ?At=2026-12-14T10:00); yoksa şimdi. Seçilen saatte canlı trafik yerine
        // o gün türünün o saatteki olağan trafiği (İBB, son 28 günün ortalaması) uygulanır.
        [BindProperty(SupportsGet = true)]
        public DateTime? At { get; set; }

        [TempData]
        public string? Message { get; set; }

        public List<RouteResult> Routes { get; private set; } = new();
        public Dictionary<string, List<PlaceCandidate>> Candidates { get; private set; } = new();
        public TourResult? Tour { get; private set; }

        // Arabayla yol (OpenRouteService; konumlar bilinmiyorsa, anahtar yoksa ya da servis cevap vermezse null)
        public CarRoute? Car { get; private set; }
        // Başlangıç ya da varış adres / koordinat noktası mı (durak değil)
        public bool Points => _points != null;
        // Arabayla süre: ORS'nin trafiksiz süresi × İBB trafik katsayısı (minibüsle aynı)
        public int CarMinutes => Car == null ? 0 : Connection.Minutes((int)Math.Round(Car.Seconds * Traffic.FreeFlowFactor));
        // Ücret tarifeleri (İBB PDF'lerinden okunur, günde bir kez güncellenir; Services/TariffService.cs)
        public FareTables Fares => tariffs.Current;
        public IReadOnlyList<TariffDocument> TariffDocs => tariffs.Docs;
        public IReadOnlyList<string> TariffProblems => tariffs.Problems;

        // Taksiyle aynı yoldan gidilirse ücret aralığı (TL; İBB tarifesi, Services/TaxiFare.cs)
        public (int Low, int High) TaxiFareOf(TaxiTariff tariff) =>
            Car == null ? (0, 0) : TaxiFare.Estimate(tariff, Car.Meters, Car.Seconds, Car.Seconds * Traffic.FreeFlowFactor);
        // Gezide her yer arası ayrı taksi: sırayla yolculuklar (başlangıç → 1. yer → ... → varış; yerler durağının
        // konumunda). Biri bulunamazsa (konum yok, ORS cevap vermedi) null
        public List<CarRoute>? TourTaxi { get; private set; }
        public int TourTaxiMinutes => TourTaxi == null ? 0 : Connection.Minutes((int)Math.Round(TourTaxi.Sum(r => r.Seconds) * Traffic.FreeFlowFactor));
        public (int Low, int High) TourTaxiFareOf(TaxiTariff tariff) =>
            TourTaxi == null ? (0, 0) : TaxiFare.EstimateRides(tariff, TourTaxi.Select(r => (r.Meters, r.Seconds, r.Seconds * Traffic.FreeFlowFactor)));
        public int CarFreeFlowMinutes => Car == null ? 0 : Connection.Minutes((int)Math.Round(Car.Seconds));
        public string? TourError { get; private set; }
        // Rota bulunamadı ama sabah 08:00'de var: o saatin araması
        // Yola çıkış saatinde başlangıç noktasının hava durumu (Open-Meteo); alınamazsa null
        public WeatherHour? Weather { get; private set; }
        public string? MorningLink { get; private set; }
        public string MorningText { get; private set; } = "Sabah 08:00 için rotaları göster";
        public string? Error { get; private set; }

        // Ekranda gösterilen başlangıç / varış: durak adı ya da "📍 adres" (From / To adreste taşınan yazıdır)
        public string FromName { get; private set; } = "";
        public string ToName { get; private set; } = "";
        public bool CanUndo { get; private set; }
        public bool CanRedo { get; private set; }

        public RouteQuery Query => new(From, To, Criterion, string.Join(",", Categories), string.Join(",", Places));

        // Metro İstanbul'un duyuruları: kapalı hatlar ve istasyonlar rotalarda kendiliğinden hesaba katılır
        public MetroStatus Metro { get; private set; } = MetroStatus.Unknown;

        // Şehir Hatları'nın bugünkü duyuruları: iptal edilen vapur hatları (saatli iptalde o saatler arasında) rotalarda kullanılmaz
        public FerryStatus Ferry { get; private set; } = FerryStatus.Unknown;

        // İETT'nin bugün geçerli duyuruları (bitişi duyurulmamış geçici değişiklikler dahil): çalışmayan hatlar, hat parçaları ve uğranmayan duraklar rotalarda kullanılmaz
        public IettStatus Iett { get; private set; } = IettStatus.Unknown;

        // İBB'nin trafik indeksi (canlı ya da seçilen saatin olağanı): otobüs, minibüs ve dolmuş süreleri buna göre uzar
        public TrafficStatus Traffic { get; private set; } = TrafficStatus.Unknown;

        // İBB'nin son 28 günlük saatlik trafiği; alınamadıysa null
        public TrafficProfile? TrafficProfile { get; private set; }

        // Tarifede süresi olmayan, eski (elle yazılmış) süresiyle bırakılan vapur hatları: ekranda "doğrulanmadı" notu
        public IReadOnlySet<string> FerryUnverified => ferryTimetable.Unverified;

        // Bugünün tarifesi. Otobüs: İETT bu gün için tarife duyurduysa o, yoksa haftanın günü.
        // Vapur: tam gün resmî tatil pazar tarifesi (Şehir Hatları tarifesi "Pazar ve resmî tatil" diyor), yoksa haftanın günü.
        public ServiceDayInfo BusDay { get; private set; } = new(ServiceCalendar.Normal(DateTime.Today));
        public ServiceDayInfo FerryDay { get; private set; } = new(ServiceCalendar.Normal(DateTime.Today));

        // Yola çıkış saati: arama anı. Durakta bekleme bu saatten itibaren hesaplanır (gelen ilk araç)
        public DateTime DepartAt { get; private set; } = DateTime.Now;

        // Şehir Hatları tarifesine göre bugün hiç seferi olmayan vapur hatları: rotalarda kullanılmaz
        public List<string> FerryNotToday => ferryTimetable.Current?.NotRunningOn(FerryDay.Day) ?? new List<string>();

        public bool HasClosures => Metro.HasClosures || Ferry.ClosedLines.Count > 0 || Iett.HasClosures;

        // Raylı hatların işletme saatleri ve sefer sıklığı (ekranda bekleme notu)
        public IReadOnlyDictionary<string, MetroService> RailServices => metroLines.Services;

        // Otobüs, vapur ve raylı sefer saatleri (bugünün ve gece yarısını geçen seferler için dünün tarifesi)
        private DepartureBoard _departures = DepartureBoard.Empty;
        // Bu aramada grafa eklenen adres / koordinat noktalarının konumu (A* tahmini için); nokta yoksa null
        private Dictionary<string, (double Lat, double Lon)>? _points;

        public int StartClock => DepartureBoard.ClockOf(DepartAt);

        // Raylı hattın sefer aralığı (saniye); bilinmiyorsa null. Süre aralığında beklemenin en iyi / en kötü hâli için
        // Bu durakta fromLine'dan toLine'a peron yürüyüşü bilinmiyor mu (ORS yolu güvenilmedi)
        public bool StationWalkUnknown(string stop, string fromLine, string toLine) =>
            metroLines.UnknownStationWalks.Contains((stop, fromLine, toLine));

        public int? HeadwayOf(string line) => RailServices.TryGetValue(line, out var service) ? service.HeadwaySec : null;

        // Karayolu adımının süresi için en iyi / en kötü katsayı: adımın başladığı saatte son 28 günün en sakin ve en yoğun
        // günü (TrafficStatus.SpreadAt; canlı ölçümün uygulandığı saatte aralık yok)
        public (double Low, double High) RoadSpread(RouteResult route, int step) =>
            Traffic.SpreadAt(TrafficProfile, DepartAt, (StartClock + (route.StepStart(step) ?? 0)) / 3600);

        // Rotanın en iyi ve en kötü durumdaki süresi (saniye)
        public (int Best, int Worst) RangeOf(RouteResult route) => route.Range(step => RoadSpread(route, step), HeadwayOf);

        // Toplu taşımayla ücret (İstanbulkart tam; Services/TransitFare.cs)
        public FareResult FareOf(RouteResult route) => TransitFare.Compute(TransitFare.LegsOf(route, Locate), Fares);

        // Gezinin ücreti: bacaklar tek sıra binişler (aktarma süresi gezi aralarında da sürer; bacak, önceki bacakların
        // yol + gezi süresi kadar sonra başlar)
        public FareResult TourFareOf(TourResult tour)
        {
            var legs = new List<FareLeg>();
            int offset = 0;
            foreach (var leg in tour.Legs)
            {
                legs.AddRange(TransitFare.LegsOf(leg.Route, Locate, offset));
                offset += leg.Route.EstimatedMinutes + (leg.Visit?.VisitMinutes ?? 0);
            }
            return TransitFare.Compute(legs, Fares);
        }

        // Haritada çizmek için rotanın / gezinin JSON verisi (Services/RouteMap.cs)
        public string MapJson(RouteResult route) => RouteMap.ToJson(RouteMap.For(route, Locate));
        public string TourMapJson(TourResult tour) => RouteMap.ToJson(RouteMap.ForTour(tour, Locate));
        // Öneri haritası: uğramadan gidilen en hızlı rota (önerilerin "+X dk yol"u buna göre) + önerilen bütün yerler
        public RouteResult? DirectRoute => Routes.Count == 0 ? null : Routes.MinBy(r => r.EstimatedMinutes);
        public string CandidatesMapJson() =>
            DirectRoute is { } direct ? RouteMap.ToJson(RouteMap.ForCandidates(direct, Candidates, Locate)) : "";
        public string TourTaxiMapJson(TourResult tour) =>
            TourTaxi is { Count: > 0 } rides ? RouteMap.ToJson(RouteMap.ForTourTaxi(rides, tour, FromName, ToName, Locate)) : "";
        public string CarMapJson() => Car == null ? "" : RouteMap.ToJson(RouteMap.ForCar(Car, FromName, ToName));

        public async Task<IActionResult> OnGetAsync()
        {
            if (MapPoint.Parse(From) == null && stops.Resolve(From) == null || MapPoint.Parse(To) == null && stops.Resolve(To) == null)
            {
                Error = "Durak bulunamadı. Lütfen ana sayfadan yeniden arayın.";
                return Page();
            }

            // Adresle gelen kategori / yer adlarından sadece bilinenleri al
            Categories = Categories.Where(places.Categories.Contains).Distinct().ToList();
            var selected = SelectedPlaces();
            if (selected.Count > TourPlanner.MaxPlaces)
            {
                TourError = $"En fazla {TourPlanner.MaxPlaces} yer seçebilirsin; ilk {TourPlanner.MaxPlaces} tanesiyle gezi oluşturuldu.";
                selected = selected.Take(TourPlanner.MaxPlaces).ToList();
            }
            Places = selected.Select(p => p.Name).ToList();

            // Metro İstanbul'un, Şehir Hatları'nın ve İETT'nin kapalı dediği hat ve duraklar uygulanmış graf
            await LoadStatusAsync();
            if (await PrepareAsync() is not var (network, from, to))
                return Page();

            // Her yeni arama geçmişe eklenir (geri al / yinele için)
            var history = LoadHistory();
            history.Visit(Query);
            SaveHistory(history);
            CanUndo = history.CanUndo;
            CanRedo = history.CanRedo;

            // Hava durumu: başlangıcın konumu (bilinmiyorsa İstanbul'un ortası), yola çıkış saati
            var (weatherLat, weatherLon) = Locate(from) ?? (41.01, 28.98);
            var weatherTask = weather.GetAsync(weatherLat, weatherLon, DepartAt);

            // Araba yolu ORS'den gelirken rotalar hesaplanır
            var car = Locate(from) is { } carFrom && Locate(to) is { } carTo ? carRoutes.GetAsync(carFrom, carTo) : Task.FromResult<CarRoute?>(null);

            if (Categories.Count > 0)
                Candidates = tourPlanner.FindCandidates(from, to, Categories, network: network, departures: _departures, startClock: StartClock);

            if (selected.Count > 0)
            {
                Tour = BuildTour(network, from, to, selected);
                if (Tour == null)
                    TourError = "Seçilen yerlerle bir gezi rotası oluşturulamadı.";
                else
                    TourTaxi = await TourTaxiAsync(from, to, Tour);
            }

            Routes = planner.Plan(from, to, Criterion, network, _departures, StartClock, _points);
            if (Routes.Count == 0)
                Error = NoRouteReason(from, to);
            Car = await car;
            Weather = await weatherTask;

            return Page();
        }

        public IActionResult OnPostUndo() => MoveInHistory(h => h.Undo());

        public IActionResult OnPostRedo() => MoveInHistory(h => h.Redo());

        public async Task<IActionResult> OnPostSaveAsync(int index)
        {
            await LoadStatusAsync();   // kart sırası sayfadakiyle aynı olsun: aynı kapanışlarla hesapla
            var routes = await PrepareAsync() is var (network, from, to)
                ? planner.Plan(from, to, Criterion, network, _departures, StartClock, _points)
                : new List<RouteResult>();
            if (index >= 0 && index < routes.Count)
            {
                favorites.Add(SavedRoute.From(new RouteQuery(From, To, Criterion), routes[index]));
                Message = "Rota favorilere eklendi.";
            }
            return LocalRedirect(ResultLinks.For(Query));
        }

        // Gezi rotası favorilere: sayfadaki gibi aynı kapanışlar ve yerlerle yeniden kurulur
        public async Task<IActionResult> OnPostSaveTourAsync()
        {
            var selected = SelectedPlaces().Take(TourPlanner.MaxPlaces).ToList();
            Places = selected.Select(p => p.Name).ToList();
            await LoadStatusAsync();
            if (selected.Count > 0 && await PrepareAsync() is var (network, from, to)
                && BuildTour(network, from, to, selected) is { } tour)
            {
                favorites.Add(SavedRoute.FromTour(Query, tour));
                Message = "Gezi rotası favorilere eklendi.";
            }
            return LocalRedirect(ResultLinks.For(Query));
        }

        // Adresle gelen yer adlarından bilinenler (aynı ad bir kez)
        private List<Place> SelectedPlaces() => Places.Select(places.Find).OfType<Place>().DistinctBy(p => p.Name).ToList();

        // Her parça ana sayfada seçilen ölçüte göre (vapurlu, az aktarmalı...): Plan'ın ilk kartı o ölçütün en iyisi
        private TourResult? BuildTour(Graph network, string from, string to, List<Place> selected) =>
            tourPlanner.PlanTour(from, to, selected, network, _departures, StartClock,
                (a, b, clock) => planner.Plan(a, b, Criterion, network, _departures, clock, _points, alternatives: false).FirstOrDefault());

        private IActionResult MoveInHistory(Func<SearchHistory, RouteQuery?> move)
        {
            var history = LoadHistory();
            var query = move(history);
            SaveHistory(history);

            return LocalRedirect(ResultLinks.For(query ?? Query));   // gidilecek yer yoksa olduğu yerde kal
        }

        // Bütün kaynaklara aynı anda sorulur (önbellekteyse ikisi de hemen döner)
        private async Task LoadStatusAsync()
        {
            var metro = metroStatus.GetAsync();
            var ferry = ferryStatus.GetAsync();
            var iett = iettStatus.GetAsync();
            var traffic = trafficService.GetAsync();
            var profile = trafficService.GetProfileAsync();
            var holidays = holidayService.GetAsync();
            Metro = await metro;
            Ferry = await ferry;
            Iett = await iett;
            var holidayList = await holidays;
            DepartAt = At ?? DateTime.Now;
            TrafficProfile = await profile;
            Traffic = At == null ? (await traffic).Compared(TrafficProfile) : TrafficStatus.UsualAt(TrafficProfile, DepartAt);
            var today = DepartAt.Date;
            var yesterday = today.AddDays(-1);
            BusDay = ServiceCalendar.Bus(today, Iett.AnnouncedDays);
            FerryDay = ServiceCalendar.Ferry(today, holidayList);
            _departures = new DepartureBoard(
                today: new[]
                {
                    iettGtfs.Departures.GetValueOrDefault(BusDay.Day), ferryTimetable.Departures.GetValueOrDefault(FerryDay.Day),
                    metroLines.Departures.GetValueOrDefault(ServiceCalendar.Normal(today))
                },
                yesterday: new[]
                {
                    iettGtfs.Departures.GetValueOrDefault(ServiceCalendar.Bus(yesterday, Iett.AnnouncedDays).Day),
                    ferryTimetable.Departures.GetValueOrDefault(ServiceCalendar.Ferry(yesterday, holidayList).Day),
                    metroLines.Departures.GetValueOrDefault(ServiceCalendar.Normal(yesterday))
                },
                ranges: StatedTripTimes.Waits.ToDictionary(w => w.Key, w => (w.Value.MinMinutes, w.Value.MaxMinutes)),
                windows: StatedTripTimes.ServiceWindows(graph),
                roadTraffic: Traffic.HourlyFactors(TrafficProfile, DepartAt),   // sonraki saatlerde o saatin olağan trafiği
                stationWalks: metroLines.StationWalks);                          // aktarma istasyonunda peronlar arası yürüme
        }

        // Başlangıç ve varış: durak / yer / semt adı durağa, "41.02570, 29.01352 (adres)" noktaya çevrilir. Aramanın grafı
        // (kapanışlar, trafik) kurulur; nokta varsa kopyasına nokta ve yakın duraklara yürüme eklenir. Olmazsa Error, null.
        private async Task<(Graph Network, string From, string To)?> PrepareAsync()
        {
            var fromPoint = MapPoint.Parse(From);
            var toPoint = MapPoint.Parse(To);
            string? from = fromPoint?.NodeName ?? stops.Resolve(From);
            string? to = toPoint?.NodeName ?? stops.Resolve(To);
            if (from == null || to == null)
            {
                Error = "Durak bulunamadı. Lütfen ana sayfadan yeniden arayın.";
                return null;
            }
            if (from == to)
            {
                Error = "Başlangıç ve varış aynı yer.";
                return null;
            }
            if (fromPoint == null)
                From = from;   // durak adının doğru yazımı
            if (toPoint == null)
                To = to;
            FromName = from;
            ToName = to;

            var network = await AddPointsAsync(Network(), fromPoint, toPoint);
            return network == null ? null : (network, from, to);
        }

        // Adres / koordinat noktası: graf kopyasına nokta ve yakın duraklarla yürüme bağlantıları (başlangıçta noktadan
        // durağa, varışta duraktan noktaya; OpenRouteService). Yürünebilir durak yoksa Error, null.
        private async Task<Graph?> AddPointsAsync(Graph network, MapPoint? fromPoint, MapPoint? toPoint)
        {
            if (fromPoint == null && toPoint == null)
                return network;
            var copy = network.Clone();   // asıl graf her aramada aynı kalır
            _points = new Dictionary<string, (double Lat, double Lon)>();
            foreach (var (point, toward) in new[] { (fromPoint, false), (toPoint, true) })
            {
                if (point == null)
                    continue;
                var walks = (await pointAccess.WalksAsync(point, toward)).Where(w => copy.HasStop(w.Stop)).ToList();
                if (walks.Count == 0)
                {
                    Error = $"{point.NodeName} noktasından {PointAccessService.MaxAccessSeconds / 60} dk içinde yürünebilen durak bulunamadı " +
                            $"(kuş uçuşu {PointAccessService.AccessMeters:0} m içindeki duraklara OpenRouteService'in yaya yolu süresi; servis cevap vermediyse de olur).";
                    return null;
                }
                copy.AddStop(point.NodeName);
                foreach (var (stop, seconds) in walks)
                    copy.AddDirected(new Connection
                    {
                        From = toward ? stop : point.NodeName, To = toward ? point.NodeName : stop,
                        Vehicle = WalkingNetworkBuilder.Vehicle, Line = "", DurationSec = seconds
                    });
                _points[point.NodeName] = (point.Lat, point.Lon);
            }
            return copy;
        }

        // Rota bulunamadıysa sebebi: rota yeniden denenir (1) kapanmalar uygulanmadan, (2) bugün sabah 08:00'de yola çıkılırsa,
        // (3) bugünün tarifesi uygulanmadan (seferi olmayan hatlar çıkarılmadan, sefer saati olmadan). İlk rota bulan
        // sebeptir; hiçbiri bulamazsa bu iki durak verideki hatlarla bağlanmıyor. Adres / koordinat noktasıyla aramada
        // (1) ve (3) yapılmaz (noktaların yürüme bağlantıları yeniden kurulmak zorunda kalırdı).
        private string NoRouteReason(string from, string to)
        {
            if (HasClosures && _points == null
                && planner.Plan(from, to, Criterion, Network(closures: false), _departures, StartClock, _points).Count > 0)
                return "Kapalı yollar yüzünden bu iki durak arasında rota bulunamadı: yukarıdaki duyurulardaki kapalı hat / duraklar olmasa rota vardı.";

            const int Morning = 8 * 3600;
            if (planner.Plan(from, to, Criterion, Network(), _departures, Morning, _points).Count > 0)
            {
                var morning = DepartAt.Date.AddDays(DepartAt.Hour < 8 ? 0 : 1).AddHours(8);
                MorningLink = ResultLinks.For(Query) + "&At=" + morning.ToString("yyyy-MM-ddTHH:mm");
                return $"Saat {DepartAt:HH:mm}'de bu iki durak arasında çalışan araç yok: bu saatte seferler bitmiş ya da başlamamış "
                       + $"(minibüs ve dolmuş {DepartureBoard.NightFrom / 3600}:00–0{DepartureBoard.NightUntil / 3600}:00 arası rotalara alınmıyor). "
                       + "Aynı yolculuk sabah 08:00'de yapılırsa rota var.";
            }
            if (_points == null && planner.Plan(from, to, Criterion, graph, DepartureBoard.Empty, StartClock, _points).Count > 0)
            {
                MorningLink = ResultLinks.For(Query) + "&At=" + DepartAt.Date.AddDays(1).AddHours(8).ToString("yyyy-MM-ddTHH:mm");
                MorningText = "Yarın sabah 08:00 için rotaları göster";
                return $"{DepartAt.ToString("d MMMM dddd", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))} günü bu iki durak arasında çalışan araç yok: "
                       + "yoldaki hatların bugünün tarifesinde seferi yok (ör. hafta sonu ya da bayramda çalışmayan otobüs hatları). Başka bir gün rota var.";
            }

            return _points == null
                ? "Bu iki durak arasında rota bulunamadı: saatten, günden ve kapalı yollardan bağımsız olarak verideki hatlarla bu iki durak birbirine bağlanmıyor."
                : "Bu iki nokta arasında rota bulunamadı (bugünün tarifesinde, sabah da dahil).";
        }

        // Bu aramanın grafı: bugünün tarifesinde seferi olmayan otobüs bağlantıları çıkarılmış, bildirilen kapanışlar
        // uygulanmış kopya (hiçbiri yoksa asıl graf)
        // closures: false → duyurulardaki kapanmalar uygulanmaz (rota bulunamayınca sebebini anlamak için)
        private Graph Network(bool closures = true) =>
            graph.WithoutLinks(iettGtfs.NotRunning.GetValueOrDefault(BusDay.Day) ?? new HashSet<(string, string, string)>())
                 .WithClosures(closures ? Metro.ClosedLines.Concat(Ferry.ClosedLines).Concat(FerryNotToday).Concat(Iett.ClosedLines).ToList() : new List<string>(),
                               closures ? Metro.ClosedStops : new List<string>())
                 .WithLineClosures(closures ? Iett.ClosedSegments : new(), closures ? Iett.SkippedStops : new())
                 .WithTraffic(vehicle => MinibusNetworkBuilder.Vehicles.Contains(vehicle) ? Traffic.FreeFlowFactor   // ORS: trafiksiz süre
                                       : RouteResult.IsRoad(vehicle) ? Traffic.Factor                                // İETT tarifesi: ortalama trafik (gün boyu aynı)
                                       : 1);

        // Gezinin taksiyle yolculukları: başlangıç → gezilecek yerlerin durakları → varış, her biri ayrı taksi.
        // Aynı durakta art arda iki yer varsa aradaki yolculuk yoktur (yürünür).
        private async Task<List<CarRoute>?> TourTaxiAsync(string from, string to, TourResult tour)
        {
            var stops = new List<string> { from };
            stops.AddRange(tour.Legs.Where(l => l.Visit != null).Select(l => l.Visit!.Stop));
            stops.Add(to);
            var rides = new List<CarRoute>();
            for (int i = 1; i < stops.Count; i++)
            {
                if (stops[i] == stops[i - 1])
                    continue;
                if (Locate(stops[i - 1]) is not { } a || Locate(stops[i]) is not { } b || await carRoutes.GetAsync(a, b) is not { } ride)
                    return null;
                rides.Add(ride);
            }
            return rides;
        }

        // Durağın ya da bu aramadaki adres noktasının konumu; bilinmiyorsa null
        private (double Lat, double Lon)? Locate(string stop) =>
            _points != null && _points.TryGetValue(stop, out var point) ? point
            : stopLocations.All.TryGetValue(stop, out var location) ? location : null;

        private SearchHistory LoadHistory() => SearchHistory.FromJson(HttpContext.Session.GetString(HistoryKey));

        private void SaveHistory(SearchHistory history) => HttpContext.Session.SetString(HistoryKey, history.ToJson());
    }
}
