using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CreateMyRoute.Pages
{
    public class IndexModel : PageModel
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _configuration;

        public IndexModel(IHttpClientFactory httpClientFactory, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _configuration = configuration;
        } 

        [BindProperty]
        public List<string> SelectedOptions { get; set; } = new();

        [BindProperty]
        public string From { get; set; } = "";

        [BindProperty]
        public string To { get; set; } = "";

        public List<string> AllOptions = new()
        {
            "Tarihi Yerler", "Doğal Güzellikler", "Müzeler", "Alışveriş Merkezleri", "Yöresel Lezzetler"
        };

        public void OnGet()
        {
        }

        //public IActionResult OnPost()
        //{
        //    TempData["SelectedOptions"] = string.Join(",", SelectedOptions);
        //    TempData["From"] = From;
        //    TempData["To"] = To;

        //    return RedirectToPage("/Result");
        //}






        //  public async Task<IActionResult> OnPostAsync() burada hata var:) sürekli ulaşılamadı hatası veeriyo  try cstch at ya da bul işte










        public async Task<IActionResult> OnPostAsync()
        {
            string apiKey = _configuration["Gemini:ApiKey"];

            string prompt = $"Başlangıç noktası: {From}. Varış noktası: {To}. " +
                             $"Tercih edilen kategoriler: {string.Join(", ", SelectedOptions)}. " +
                             $"Bu bilgilere göre gidilebilecek bir rota öner.";

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = prompt }
                        }
                    }
                }
            };

            var client = _httpClientFactory.CreateClient();
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent?key={apiKey}";

            var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
            var response = await client.PostAsync(url, content);
            var responseString = await response.Content.ReadAsStringAsync();

            string resultText = "Cevap alınamadı.";

            if (response.IsSuccessStatusCode)
            {
                using var doc = JsonDocument.Parse(responseString);
                resultText = doc.RootElement
                    .GetProperty("candidates")[0]
                    .GetProperty("content")
                    .GetProperty("parts")[0]
                    .GetProperty("text")
                    .GetString() ?? "Cevap alınamadı.";
            }

            TempData["GeminiResult"] = resultText;

            return RedirectToPage("/Result");
        }
    }
}