// ============================================================
// Index.cshtml.cs — IndexModel: ana sayfa (arama formu)
// İçindekiler:
//   - OnGet: sayfayı açar, favorileri yükler
//   - OnPostAsync: formu alır, yazılan yerleri durağa ya da noktaya çevirir (StopIndex, koordinat, adres araması,
//     gerekirse yapay zekâdan konum), sonuç sayfasına gönderir
//   - OnPostDeleteFavorite: favori siler
//   - OnGetSuggest: otomatik tamamlama önerileri (Trie)
//   - ResolveAsync, AskAiAsync, NoteIfNotStop, NotFoundMessage: yardımcılar
// ============================================================
//Sayfanın arkasındaki C# sınıfı (PageModel)-düğmeye basınca ne olacağı
//[BindProperty] etiketi "formdaki kutuya yazılanı bu değişkene koy" demektir
//OnGet(): Sayfa ilk açıldığında çalışır (tarayıcı adresi yazıp girdiğinde).
//OnPost(): Formdaki düğmeye basıldığında çalışır.

using System.ComponentModel.DataAnnotations;
using CreateMyRoute.DataStructures;
using CreateMyRoute.Models;
using CreateMyRoute.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CreateMyRoute.Pages
{
    public class IndexModel(StopIndex stops, Trie trie, FavoriteStore favorites, PlaceStore places, AiPlaceLocator ai,
                            PointAccessService pointAccess) : PageModel
    {
        [BindProperty]
        [Required(ErrorMessage = "Lütfen başlangıç durağını girin.")]
        public string From { get; set; } = "";

        [BindProperty]
        [Required(ErrorMessage = "Lütfen varış durağını girin.")]
        public string To { get; set; } = "";

        [BindProperty]
        public RouteCriterion Criterion { get; set; } = RouteCriterion.Fastest;

        // Yol üstünde gezmek istenen kategoriler (boşsa sadece ulaşım rotası)
        [BindProperty]
        public List<string> Categories { get; set; } = new();

        public List<string> AllCategories => places.Categories;
        public List<SavedRoute> Favorites { get; private set; } = new();

        public void OnGet()
        {
            Favorites = favorites.GetAll();
        }

        [TempData]
        public string? Message { get; set; }

        public async Task<IActionResult> OnPostAsync()
        {
            if (ModelState.IsValid)
            {
                var notes = new List<string>();
                string? from = await ResolveAsync(From, notes);
                string? to = await ResolveAsync(To, notes);

                if (from == null)
                    ModelState.AddModelError(nameof(From), NotFoundMessage(From));
                if (to == null)
                    ModelState.AddModelError(nameof(To), NotFoundMessage(To));
                if (from != null && from == to)
                    ModelState.AddModelError(nameof(To), "Varış durağı başlangıçla aynı olamaz.");

                if (ModelState.IsValid)
                {
                    var categories = Categories.Where(AllCategories.Contains);
                    var query = new RouteQuery(from!, to!, Criterion, string.Join(",", categories));
                    if (notes.Count > 0)
                        Message = string.Join(" ", notes);   // sonuç sayfasında gösterilir
                    return LocalRedirect(ResultLinks.For(query));
                }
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

        // Yazılanı durağa ya da noktaya çevir: durak, gezi yeri ya da bölge adı (binary search); koordinat
        // ("41.02570, 29.01352", Konumum düğmesi); adres (OpenStreetMap Nominatim); hiçbiri değilse en yakın
        // durağı yapay zekâya sor. Nokta "41.02570, 29.01352 (adres)" yazısı olarak döner (sonuç sayfası yürümeyi ekler).
        private async Task<string?> ResolveAsync(string input, List<string> notes)
        {
            string? stop = stops.Resolve(input);
            if (stop != null)
            {
                NoteIfNotStop(input, stop, notes);
                return stop;
            }
            if (MapPoint.Parse(input) is MapPoint point)
                return point.Text;
            if (await pointAccess.GeocodeAsync(input) is MapPoint found)
            {
                notes.Add($"\"{input.Trim()}\" adresi OpenStreetMap (Nominatim) adres aramasıyla bulundu: {found.Label ?? found.Coordinates}. " +
                          "Adresten durağa yürüme süreye dahil; yanlış yer bulunduysa koordinat yazabilirsin (Haritalar'dan kopyalanır).");
                return found.Text;
            }
            return await AskAiAsync(input, notes);
        }

        private async Task<string?> AskAiAsync(string input, List<string> notes)
        {
            // Yapay zekâ yerin konumunu verir; nokta koordinat yazılmış gibi işlenir (yakın duraklar ve yürüme süresi bizim)
            if (await ai.FindLocationAsync(input) is not MapPoint found)
                return null;
            notes.Add($"\"{input.Trim()}\" durak listemizde ve adres aramasında yok; konumu yapay zekâdan alındı ({found.Coordinates}), " +
                      "birkaç yüz metre sapabilir. Duraktan oraya yürüme süreye dahil; yanlışsa koordinat yazabilirsin (Haritalar'dan kopyalanır).");
            return found.Text;
        }

        // "Talatpaşa" yazıldıysa ve Gültepe'ye çevrildiyse kullanıcıya söyle
        private static void NoteIfNotStop(string input, string? stop, List<string> notes)
        {
            if (stop != null && Trie.Normalize(input.Trim()) != Trie.Normalize(stop))
                notes.Add($"\"{input.Trim()}\" için en yakın durak olarak {stop} kullanıldı.");
        }

        private string NotFoundMessage(string input)
        {
            var suggestions = trie.StartsWith(input, 3);
            return suggestions.Count == 0
                ? $"\"{input}\" adlı bir durak bulunamadı."
                : $"\"{input}\" bulunamadı. Bunu mu demek istediniz: {string.Join(", ", suggestions)}";
        }
    }
}
