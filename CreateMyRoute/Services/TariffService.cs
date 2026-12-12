// ============================================================
// TariffService.cs — ücret tarifelerini İBB'nin sitesinden kendiliğinden günceller
// İçindekiler:
//   - TariffDocument: dört tarife belgesi (taksi, İstanbulkart, minibüs, dolmuş), hangi dosyadan okunduğu, geçerlilik tarihi
//   - Current: hesapta kullanılan tablolar (FareTables); açılışta diskteki son tarifeden hemen hazır
//   - ExecuteAsync: günde bir kez İBB'nin "Ücret Tarifeleri" sayfasındaki PDF'leri indirip okur
// ============================================================
// Kaynak: https://tuhim.ibb.gov.tr/ucret-tarifeler/ (İBB Toplu Ulaşım Hizmetleri Müdürlüğü). PDF'lerin adresi her yeni
// kararda değiştiği için sayfadaki bağlantı yazısından bulunur ("Taksi Taşımacılığı Ücret Tarifesi" gibi).
// Sıra: App_Data/tarife/*.pdf (İBB'den indirilmiş son tarife), yoksa ya da okunamazsa Data/tarife/*.pdf (projeyle gelen).
// İndirilen yeni PDF okunamazsa (İBB düzeni değiştirdiyse) eskisi kullanılmaya devam eder ve ekranda yazar (Problems).
using System.Text.RegularExpressions;

namespace CreateMyRoute.Services
{
    // Name: ekrandaki adı; ValidFrom: PDF'teki geçerlilik tarihi; Downloaded: İBB'den indirilmiş mi (değilse projeyle gelen kopya)
    public record TariffDocument(string Name, DateOnly? ValidFrom, bool Downloaded);

    public class TariffService : BackgroundService
    {
        public const string HttpClientName = "IbbTarife";

        private const string PageUrl = "https://tuhim.ibb.gov.tr/ucret-tarifeler/";
        private static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);

        // Dosya adı, sayfadaki bağlantı yazısının başı, ekrandaki adı
        private static readonly (string File, string Link, string Name)[] Documents =
        {
            ("taksi", "TAKSİ TAŞIMACILIĞI", "taksi"),
            ("istanbulkart", "İSTANBULKART", "İstanbulkart"),
            ("minibus", "MİNİBÜS", "minibüs"),
            ("dolmus", "TAKSİ DOLMUŞ", "taksi dolmuş")
        };

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<TariffService> _logger;
        private readonly string _bundled;
        private readonly string _downloaded;
        private readonly object _gate = new();
        private readonly Dictionary<string, object> _parts = new();
        private readonly Dictionary<string, TariffDocument> _docs = new();
        private readonly Dictionary<string, string> _problems = new();

        public TariffService(IHttpClientFactory httpClientFactory, IWebHostEnvironment env, ILogger<TariffService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
            _bundled = Path.Combine(env.ContentRootPath, "Data", "tarife");
            _downloaded = Path.Combine(env.ContentRootPath, "App_Data", "tarife");
            foreach (var (file, _, name) in Documents)
            {
                if (!LoadFile(file, Path.Combine(_downloaded, file + ".pdf"), downloaded: true)
                    && !LoadFile(file, Path.Combine(_bundled, file + ".pdf"), downloaded: false))
                    throw new InvalidOperationException($"Data/tarife/{file}.pdf okunamadı ({name} tarifesi)");
            }
            Current = Build();
        }

        public FareTables Current { get; private set; }

        public IReadOnlyList<TariffDocument> Docs
        {
            get { lock (_gate) return Documents.Select(d => _docs[d.File]).ToList(); }
        }

        // Ekranda yazılacak sorunlar: "İBB'deki yeni minibüs tarifesi okunamadı; 20.07.2026 tarifesi kullanılıyor"
        public IReadOnlyList<string> Problems
        {
            get { lock (_gate) return _problems.Values.ToList(); }
        }

        // Metinden belgenin tablosu; okunamazsa null
        internal static object? Parse(string file, string text) => file switch
        {
            "taksi" => TariffParser.Taxi(text),
            "istanbulkart" => TariffParser.Card(text),
            "minibus" => TariffParser.Minibus(text),
            "dolmus" => TariffParser.Dolmus(text),
            _ => null
        };

        // Sayfadaki PDF bağlantıları: yazısı (etiketler çıkarılmış, büyük harf) → adres
        internal static Dictionary<string, string> FindLinks(string html, Uri page)
        {
            var result = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(html, @"<a[^>]*href=""([^""]+\.pdf)""[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase))
            {
                string label = Regex.Replace(System.Net.WebUtility.HtmlDecode(Regex.Replace(m.Groups[2].Value, "<[^>]+>", " ")), @"\s+", " ").Trim()
                    .ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
                foreach (var (file, link, _) in Documents)
                    if (label.StartsWith(link) && !result.ContainsKey(file))
                        result[file] = new Uri(page, m.Groups[1].Value).AbsoluteUri;
            }
            return result;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RefreshAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "İBB ücret tarifeleri kontrol edilemedi");
                }
                await Task.Delay(CheckEvery, stoppingToken);
            }
        }

        private async Task RefreshAsync(CancellationToken ct)
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            var links = FindLinks(await client.GetStringAsync(PageUrl, ct), new Uri(PageUrl));
            foreach (var (file, _, name) in Documents)
            {
                if (!links.TryGetValue(file, out var url))
                {
                    SetProblem(file, $"İBB'nin tarife sayfasında {name} tarifesinin bağlantısı bulunamadı; {DateText(file)} tarifesi kullanılıyor.");
                    continue;
                }
                byte[] pdf = await client.GetByteArrayAsync(url, ct);
                string target = Path.Combine(_downloaded, file + ".pdf");
                string current = File.Exists(target) ? target : Path.Combine(_bundled, file + ".pdf");
                byte[] old = File.Exists(current) ? await File.ReadAllBytesAsync(current, ct) : Array.Empty<byte>();
                if (pdf.AsSpan().SequenceEqual(old))
                {
                    SetProblem(file, null);   // değişmemiş
                    continue;
                }

                var part = TryParse(file, pdf, out var validFrom);
                if (part == null)
                {
                    SetProblem(file, $"İBB'deki yeni {name} tarifesi okunamadı (PDF'in düzeni değişmiş olabilir); {DateText(file)} tarifesi kullanılıyor.");
                    continue;
                }
                Directory.CreateDirectory(_downloaded);
                await File.WriteAllBytesAsync(target, pdf, ct);
                lock (_gate)
                {
                    _parts[file] = part;
                    _docs[file] = new TariffDocument(name, validFrom, Downloaded: true);
                    _problems.Remove(file);
                    Current = Build();
                }
                _logger.LogInformation("İBB {Name} tarifesi güncellendi ({ValidFrom} tarihinden geçerli)", name, validFrom);
            }
            _logger.LogInformation("İBB ücret tarifeleri kontrol edildi ({Count} bağlantı bulundu, {Problems} sorun)", links.Count, Problems.Count);
        }

        private bool LoadFile(string file, string path, bool downloaded)
        {
            if (!File.Exists(path))
                return false;
            var part = TryParse(file, File.ReadAllBytes(path), out var validFrom);
            if (part == null)
            {
                _logger.LogWarning("{Path} okunamadı", path);
                return false;
            }
            _parts[file] = part;
            _docs[file] = new TariffDocument(Documents.First(d => d.File == file).Name, validFrom, downloaded);
            return true;
        }

        private object? TryParse(string file, byte[] pdf, out DateOnly? validFrom)
        {
            validFrom = null;
            try
            {
                string text = TariffParser.Text(pdf);
                validFrom = TariffParser.ValidFrom(text);
                return Parse(file, text);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "{File} tarifesi PDF'i okunamadı", file);
                return null;
            }
        }

        private FareTables Build() => new(
            (IReadOnlyList<TaxiTariff>)_parts["taksi"], (CardTariff)_parts["istanbulkart"],
            (MinibusTariff)_parts["minibus"], (Dictionary<string, decimal>)_parts["dolmus"]);

        private void SetProblem(string file, string? problem)
        {
            lock (_gate)
            {
                if (problem == null)
                    _problems.Remove(file);
                else
                    _problems[file] = problem;
            }
        }

        private string DateText(string file)
        {
            lock (_gate)
                return _docs[file].ValidFrom?.ToString("dd.MM.yyyy") ?? "son okunan";
        }
    }
}
