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
        public async Task<IActionResult> OnPostAsync()
        {
            string apiKey = _configuration["Gemini:ApiKey"];

            string prompt = $"Başlangıç noktası: {From}. Varış noktası: {To}. " +
                            $"Tercih edilen kategoriler: {string.Join(", ", SelectedOptions)}. " +
                            $"Bu bilgilere göre gidilebilecek farklı rotalar öner bu seçenekleri sadece tablo halinde ver, başka hiçbir açıklama, giriş cümlesi ya da yorum ekleme.)" +
                            $"Tablodaki HER hücreyi doldurmak zorunludur, sütunlar dahil hiçbir hücreyi boş bırakma, bilgi kısıtlıysa bile en az kısa bir açıklama yaz.";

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
                },

                generationConfig = new
                {
                    maxOutputTokens = 4096, 
                    temperature = 0.7
                }
                
            };

            var client = _httpClientFactory.CreateClient();
            string url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-3.6-flash:generateContent?key={apiKey}";

            var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
      
            var response = await client.PostAsync(url, content);
            var responseString = await response.Content.ReadAsStringAsync();

            // burada sıkıntı var yaniii ekrana uygun rota aranıyo yazmıyor, 503 geçene dek while döngüsü doğru çalışıyor mu emin değilim kotam doldu, test edemedim detaylıca:)
            // 429 hatası çok token yiyor so while döngüsünü dzetlmemm gerek=> while da sıkıntı var
            // tablolarda uygun başlıklarda cevpalar yazmıyor.
            //tablolar bazı başlıklar altında boş kalıyor meeala kaç dk olduğu yazıyor ama nereye gideceiğim yazmıyor?????

            while (true)
            {
                response = await client.PostAsync(url, content);
                responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                    break; // başarılı, döngüden çık

                if ((int)response.StatusCode == 429)
                {
                    System.Diagnostics.Debug.WriteLine("Kota doldu, tekrar denenmiyor.");
                    break; // kota dolduysa tekrar denemenin anlamı yok, hemen çık
                }

                if (response.StatusCode != System.Net.HttpStatusCode.ServiceUnavailable)
                    break; // 503 dışında bir hata, döngüden çık

                System.Diagnostics.Debug.WriteLine("Uygun rota aranıyor...");
                await Task.Delay(2000); // 503 ise bekle ve tekrar dene
            }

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