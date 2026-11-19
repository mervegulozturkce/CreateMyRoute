using CreateMyRoute.Models;
using CreateMyRoute.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CreateMyRoute.Pages
{
    public class ResultModel(RoutePlanner planner, StopIndex stops, FavoriteStore favorites) : PageModel
    {
        private const string HistoryKey = "SearchHistory";

        [BindProperty(SupportsGet = true)]
        public string From { get; set; } = "";

        [BindProperty(SupportsGet = true)]
        public string To { get; set; } = "";

        [BindProperty(SupportsGet = true)]
        public RouteCriterion Criterion { get; set; } = RouteCriterion.Fastest;

        [TempData]
        public string? Message { get; set; }

        public List<RouteResult> Routes { get; private set; } = new();
        public string? Error { get; private set; }
        public bool CanUndo { get; private set; }
        public bool CanRedo { get; private set; }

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

            // Her yeni arama geçmişe eklenir (geri al / yinele için)
            var history = LoadHistory();
            history.Visit(new RouteQuery(From, To, Criterion));
            SaveHistory(history);
            CanUndo = history.CanUndo;
            CanRedo = history.CanRedo;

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
            return RedirectToPage(new { from = From, to = To, criterion = Criterion });
        }

        private IActionResult MoveInHistory(Func<SearchHistory, RouteQuery?> move)
        {
            var history = LoadHistory();
            var query = move(history);
            SaveHistory(history);

            query ??= new RouteQuery(From, To, Criterion);   // gidilecek yer yoksa olduğu yerde kal
            return RedirectToPage(new { from = query.From, to = query.To, criterion = query.Criterion });
        }

        private SearchHistory LoadHistory() => SearchHistory.FromJson(HttpContext.Session.GetString(HistoryKey));

        private void SaveHistory(SearchHistory history) => HttpContext.Session.SetString(HistoryKey, history.ToJson());
    }
}
