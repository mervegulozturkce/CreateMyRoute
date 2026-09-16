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
            "Tarihi Yerler", "Doğal Güzellikler", "Müzeler", "Alışveriş Merkezleri", "Yöresel Lezzetler", "Deniz manzaralı", "Yürüyüş dostu", "Toplu taşıma"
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












       // geminide tablo halinde yazıyor burya çekinde düz met,ne dönüşüyor  sayfada tablo yaparak bunu çözebilirim.











        public async Task<IActionResult> OnPostAsync()
        {
            string apiKey = _configuration["Gemini:ApiKey"];

            string prompt = $"Başlangıç noktası: {From}. Varış noktası: {To}. " +
                             $"Tercih edilen kategoriler: {string.Join(", ", SelectedOptions)}. " +
                             $"Bu bilgilere göre gidilebilecek farklı rotalar öner bu seçenekleri tablo halinde yaz)";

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
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-3.6-flash:generateContent?key={apiKey}";

            var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
            var response = await client.PostAsync(url, content);
            var responseString = await response.Content.ReadAsStringAsync();

            System.Diagnostics.Debug.WriteLine($"STATUS: {response.StatusCode}");
            System.Diagnostics.Debug.WriteLine($"BODY: {responseString}");

            string resultText = "Uygun rota bulunamadı.";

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