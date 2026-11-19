using System.ComponentModel.DataAnnotations;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CreateMyRoute.Pages
{
    public class IndexModel(StopIndex stops, Trie trie, FavoriteStore favorites) : PageModel
    {
        [BindProperty]
        [Required(ErrorMessage = "Lütfen başlangıç durağını girin.")]
        public string From { get; set; } = "";

        [BindProperty]
        [Required(ErrorMessage = "Lütfen varış durağını girin.")]
        public string To { get; set; } = "";

        [BindProperty]
        public RouteCriterion Criterion { get; set; } = RouteCriterion.Fastest;

        public List<SavedRoute> Favorites { get; private set; } = new();

        public void OnGet()
        {
            Favorites = favorites.GetAll();
        }

        public IActionResult OnPost()
        {
            if (ModelState.IsValid)
            {
                // Kullanıcının yazdığını ("kadikoy") gerçek durak adına ("Kadıköy") çevir: binary search
                string? from = stops.Resolve(From);
                string? to = stops.Resolve(To);

                if (from == null)
                    ModelState.AddModelError(nameof(From), NotFoundMessage(From));
                if (to == null)
                    ModelState.AddModelError(nameof(To), NotFoundMessage(To));
                if (from != null && from == to)
                    ModelState.AddModelError(nameof(To), "Varış durağı başlangıçla aynı olamaz.");

                if (ModelState.IsValid)
                    return RedirectToPage("/Result", new { from, to, criterion = Criterion });
            }

            Favorites = favorites.GetAll();
            return Page();
        }

        public IActionResult OnPostDeleteFavorite(int index)
        {
            favorites.Remove(index);
            return RedirectToPage();
        }

        // Otomatik tamamlama: kutuya yazılan ön eke uyan durak adları (Trie)
        public JsonResult OnGetSuggest(string? q) => new(trie.StartsWith(q ?? "", 8));

        private string NotFoundMessage(string input)
        {
            var suggestions = trie.StartsWith(input, 3);
            return suggestions.Count == 0
                ? $"\"{input}\" adlı bir durak bulunamadı."
                : $"\"{input}\" bulunamadı. Bunu mu demek istediniz: {string.Join(", ", suggestions)}";
        }
    }
}
