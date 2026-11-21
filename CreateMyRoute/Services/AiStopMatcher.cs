//Kullanıcı "Nereden" kutusuna "Vadistanbul AVM" yazdı.
//Listemizde böyle bir durak yok. Eskiden uygulama "bulunamadı" deyip bırakıyordu.
//Her AVM'yi, hastaneyi, okulu listeye eklemek. İstanbul'da on binlerce yer var.
//Hepsini CSV'ye yazmak imkânsız ve dosya şişer. Bilmediğimiz yeri yapay zekâya sormak.
//Gemini İstanbul'u biliyor: "Vadistanbul AVM, Seyrantepe'de" diyebilir.
//Biz de ona bizim durak listemizi verip "bunlardan hangisi en yakın?" diye soruyoruz.
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Listemizde olmayan bir yer yazılınca ("Vadistanbul AVM") yapay zekâya
    // "bizim duraklarımızdan hangisi buna en yakın?" diye sorar.
    // AI sadece isim eşleştirir; rotayı yine kendi grafımız ve algoritmalarımız bulur.
    // API key yoksa hiç çalışmaz, uygulama eskisi gibi devam eder.
    public class AiStopMatcher(IHttpClientFactory httpClientFactory, IConfiguration configuration, StopIndex stops)
    {
        public const string HttpClientName = "Gemini";

        // Sırayla denenir: ilki yoğunsa (503) yedeğe geçilir
        private static readonly string[] Models = { "gemini-3.5-flash-lite", "gemini-3.5-flash" };

        // Aynı yer için AI'a tekrar tekrar sorulmasın: normalize edilmiş ad → bulunan durak (null = bulunamadı)
        private readonly ConcurrentDictionary<string, string?> _cache = new();

        private string? ApiKey => configuration["Gemini:ApiKey1"];

        public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);

        // Bulursa bizim listemizdeki durak adını, bulamazsa ya da AI'a ulaşılamazsa null döner
        public async Task<string?> FindNearestStopAsync(string placeName)
        {
            if (!IsEnabled || string.IsNullOrWhiteSpace(placeName))
                return null;

            string key = Trie.Normalize(placeName.Trim());
            if (_cache.TryGetValue(key, out var cached))
                return cached;

            string? answer = await AskAsync(BuildPrompt(placeName.Trim()));

            // AI'ın cevabı ancak bizim listemizde varsa kabul edilir (binary search ile kontrol)
            string? stop = answer == null ? null : stops.Resolve(answer.Trim().Trim('"', '.', '*'));

            if (answer != null)          // AI cevap verdiyse (bulsa da bulmasa da) sonucu hatırla
                _cache[key] = stop;
            return stop;
        }

        private string BuildPrompt(string placeName) =>
            $"""
            İstanbul'da "{placeName}" adlı yere toplu taşımayla gitmek için en yakın durak aşağıdaki listeden hangisi?
            Sadece listedeki durak adını, listede yazdığı gibi yaz; başka hiçbir şey yazma.
            Yer İstanbul'da değilse ya da listede yakın bir durak yoksa sadece YOK yaz.

            Duraklar: {string.Join(", ", stops.Names)}
            """;

        // Gemini'ye sorar, metin cevabı döner; hata / zaman aşımı / boş cevapta null
        private async Task<string?> AskAsync(string prompt)
        {
            var body = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = new { temperature = 0, maxOutputTokens = 1024 }
            };
            string json = JsonSerializer.Serialize(body);
            var client = httpClientFactory.CreateClient(HttpClientName);

            foreach (var model in Models)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={ApiKey}";
                try
                {
                    using var response = await client.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));

                    if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
                        continue;   // model yoğun, yedeği dene
                    if (!response.IsSuccessStatusCode)
                        return null;   // key hatalı, kota doldu vb.: AI'sız devam

                    return ReadText(await response.Content.ReadAsStringAsync());
                }
                catch (TaskCanceledException)
                {
                    return null;   // zamanında cevap gelmedi
                }
                catch (HttpRequestException)
                {
                    return null;   // internet yok vb.
                }
            }
            return null;
        }

        // Gemini cevabından candidates[0].content.parts[0].text alanını çıkarır
        private static string? ReadText(string responseJson)
        {
            try
            {
                using var doc = JsonDocument.Parse(responseJson);
                if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                    candidates.GetArrayLength() > 0 &&
                    candidates[0].TryGetProperty("content", out var content) &&
                    content.TryGetProperty("parts", out var parts) &&
                    parts.GetArrayLength() > 0 &&
                    parts[0].TryGetProperty("text", out var text))
                {
                    return text.GetString();
                }
            }
            catch (JsonException) { }
            return null;
        }
    }
}
