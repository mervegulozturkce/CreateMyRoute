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
        FavoriteStore favorites) : PageModel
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

        [TempData]
        public string? Message { get; set; }

        public List<RouteResult> Routes { get; private set; } = new();
        public Dictionary<string, List<PlaceCandidate>> Candidates { get; private set; } = new();
        public TourResult? Tour { get; private set; }
        public string? TourError { get; private set; }
        public string? Error { get; private set; }
        public bool CanUndo { get; private set; }
        public bool CanRedo { get; private set; }

        public RouteQuery Query => new(From, To, Criterion, string.Join(",", Categories), string.Join(",", Places));

        public IActionResult OnGet()
        {
            string? from = stops.Resolve(From);
            string? to = stops.Resolve(To);
            if (from == null || to == null)
            {
                Error = "Durak bulunamadı. Lütfen ana sayfadan yeniden arayın.";
                return Page();
            }
            From = from;
            To = to;

            // Adresle gelen kategori / yer adlarından sadece bilinenleri al
            Categories = Categories.Where(places.Categories.Contains).Distinct().ToList();
            var selected = Places.Select(places.Find).OfType<Place>().DistinctBy(p => p.Name).ToList();
            if (selected.Count > TourPlanner.MaxPlaces)
            {
                TourError = $"En fazla {TourPlanner.MaxPlaces} yer seçebilirsin; ilk {TourPlanner.MaxPlaces} tanesiyle gezi oluşturuldu.";
                selected = selected.Take(TourPlanner.MaxPlaces).ToList();
            }
            Places = selected.Select(p => p.Name).ToList();

            // Her yeni arama geçmişe eklenir (geri al / yinele için)
            var history = LoadHistory();
            history.Visit(Query);
            SaveHistory(history);
            CanUndo = history.CanUndo;
            CanRedo = history.CanRedo;

            if (Categories.Count > 0)
                Candidates = tourPlanner.FindCandidates(From, To, Categories);

            if (selected.Count > 0)
            {
                Tour = tourPlanner.PlanTour(From, To, selected);
                if (Tour == null)
                    TourError = "Seçilen yerlerle bir gezi rotası oluşturulamadı.";
            }

            Routes = planner.Plan(From, To, Criterion);
            if (Routes.Count == 0)
                Error = "Bu iki durak arasında rota bulunamadı.";

            return Page();
        }

        public IActionResult OnPostUndo() => MoveInHistory(h => h.Undo());

        public IActionResult OnPostRedo() => MoveInHistory(h => h.Redo());

        public IActionResult OnPostSave(int index)
        {
            var routes = planner.Plan(From, To, Criterion);
            if (index >= 0 && index < routes.Count)
            {
                favorites.Add(SavedRoute.From(new RouteQuery(From, To, Criterion), routes[index]));
                Message = "Rota favorilere eklendi.";
            }
            return LocalRedirect(ResultLinks.For(Query));
        }

        private IActionResult MoveInHistory(Func<SearchHistory, RouteQuery?> move)
        {
            var history = LoadHistory();
            var query = move(history);
            SaveHistory(history);

            return LocalRedirect(ResultLinks.For(query ?? Query));   // gidilecek yer yoksa olduğu yerde kal
        }

        private SearchHistory LoadHistory() => SearchHistory.FromJson(HttpContext.Session.GetString(HistoryKey));

        private void SaveHistory(SearchHistory history) => HttpContext.Session.SetString(HistoryKey, history.ToJson());
    }
}
