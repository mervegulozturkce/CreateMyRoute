using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CreateMyRoute.Pages
{
    public class ResultModel : PageModel
    {
        public string GeminiResult { get; set; } = "";

        public void OnGet()
        {
            GeminiResult = TempData["GeminiResult"] as string ?? "Herhangi bir sonuç bulunamadı.";
            GeminiResult = GeminiResult.Replace("Seçenek", "\nSeçenek");
        }
    }
}