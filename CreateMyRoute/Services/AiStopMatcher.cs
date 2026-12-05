// ============================================================
// AiStopMatcher.cs — listede olmayan yer adı için en yakın durağı yapay zekâya (Gemini) sorar
// İçindekiler:
//   - FindNearestStopAsync: önce kendi listemiz, yoksa yapay zekâ
//   - BuildPrompt, AskAsync, ReadText: kısa istem, istek, cevabı okuma
//   - ToStop: yapay zekânın cevabını bizim durak adımıza çevirir
// ============================================================
//Kullanıcı "Nereden" kutusuna "Vadistanbul AVM" yazdı.
//Listemizde böyle bir durak yok. Eskiden uygulama "bulunamadı" deyip bırakıyordu.
//Her AVM'yi, hastaneyi, okulu listeye eklemek. İstanbul'da on binlerce yer var.
//Hepsini CSV'ye yazmak imkânsız ve dosya şişer. Bilmediğimiz yeri yapay zekâya sormak.
//Gemini İstanbul'u biliyor: "Vadistanbul AVM, Seyrantepe'de" diyebilir.
//Biz de ona bizim durak listemizi verip "bunlardan hangisi en yakın?" diye soruyoruz.
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CreateMyRoute.DataStructures;

namespace CreateMyRoute.Services
{
    // Listemizde olmayan bir yer yazılınca ("Vadistanbul AVM") yapay zekâya
    // "buna en yakın istasyon hangisi?" diye sorar, cevabı kendi durak listemizde arar.
    // AI sadece isim söyler; rotayı yine kendi grafımız ve algoritmalarımız bulur.
    // API key yoksa hiç çalışmaz, uygulama eskisi gibi devam eder.
    //
    // Token tasarrufu: durak listesini (791 ad, ~4.100 token) AI'a göndermiyoruz; kısa soru ~55 token.
    // AI'ın verdiği adı listemize biz çeviriyoruz (binary search, olmazsa Trie).
    public class AiStopMatcher(IHttpClientFactory httpClientFactory, IConfiguration configuration, StopIndex stops, Trie trie)
    {
        public const string HttpClientName = "Gemini";

        // Sırayla denenir: ilki yoğunsa (503) ya da kotası dolduysa (429) yedeğe geçilir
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

            // AI'ın cevabı ancak bizim listemizde varsa kabul edilir
            string? stop = answer == null ? null : ToStop(answer);

            if (answer != null)          // AI cevap verdiyse (bulsa da bulmasa da) sonucu hatırla
                _cache[key] = stop;
            return stop;
        }

        private static string BuildPrompt(string placeName) =>
            $"""
            İstanbul'daki "{placeName}" için en yakın raylı sistem istasyonu, metrobüs durağı ya da vapur iskelesi hangisi?
            Cümle kurma, açıklama yapma; sadece adını yaz, örneğin: Kadıköy. Bilmiyorsan ya da yer İstanbul'da değilse YOK yaz.
            """;

        // AI'ın cevabını bizim durak adımıza çevirir. Örnekler:
        // "Seyrantepe" → Seyrantepe (binary search ile birebir)
        // "**Florya (Marmaray)** istasyonu" → Florya
        // "Davutpaşa-Yıldız Teknik Üniversitesi" → listede yok → ilk kelimeyle Trie önerisi: Davutpaşa-YTÜ
        private string? ToStop(string answer)
        {
            string text = answer.Trim();
            var bold = Regex.Match(text, @"\*\*(.+?)\*\*");
            if (bold.Success)
                text = bold.Groups[1].Value;                                  // kalın yazılan ad
            text = text.Split('\n')[0];
            text = Regex.Replace(text, @"\(.*?\)", "");                       // parantez içi: (Marmaray)
            text = Regex.Replace(text, @"\s+(metro\s+|tramvay\s+)?(istasyonu|durağı|iskelesi)\b.*$", "", RegexOptions.IgnoreCase);
            text = text.Trim().Trim('"', '\'', '.', '*').Trim();

            if (text.Length == 0 || text.Equals("YOK", StringComparison.OrdinalIgnoreCase))
                return null;

            string? stop = stops.Resolve(text);
            if (stop != null)
                return stop;

            // Kısa bir adsa (cümle değilse) ilk kelimesiyle başlayan durağı dene
            string[] words = text.Split(' ', '-', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 4)
                return null;
            return trie.StartsWith(words[0], 1).Select(stops.Resolve).FirstOrDefault(s => s != null);
        }

        // Gemini'ye sorar, metin cevabı döner; hata / zaman aşımı / boş cevapta null
        private async Task<string?> AskAsync(string prompt)
        {
            var body = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } },
                generationConfig = new { temperature = 0, maxOutputTokens = 64 }   // cevap tek bir ad: uzun cevaba izin verme
            };
            string json = JsonSerializer.Serialize(body);
            var client = httpClientFactory.CreateClient(HttpClientName);

            foreach (var model in Models)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
                try
                {
                    // Anahtar adreste değil başlıkta gider: adresler loglara düşebilir
                    using var request = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    };
                    request.Headers.Add("x-goog-api-key", ApiKey);
                    using var response = await client.SendAsync(request);

                    if (response.StatusCode is System.Net.HttpStatusCode.ServiceUnavailable or System.Net.HttpStatusCode.TooManyRequests)
                        continue;   // model yoğun ya da bu modelin kotası doldu, yedeği dene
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
