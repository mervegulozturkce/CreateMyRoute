// ============================================================
// StartupTimer.cs — açılışta grafın kurulmasının adım adım süresi
// İçindekiler:
//   - Mark: son işaretten bu yana geçen süreyi adın altına yazar
//   - TotalMs / Summary: toplam ve "adım 120 ms, adım 45 ms" biçiminde özet (log'a tek satır)
// ============================================================
using System.Diagnostics;

namespace CreateMyRoute.Services
{
    public class StartupTimer
    {
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private readonly List<(string Step, long Ms)> _steps = new();
        private long _last;

        public long TotalMs => _watch.ElapsedMilliseconds;

        public string Summary => string.Join(", ", _steps.Select(s => $"{s.Step} {s.Ms} ms"));

        public void Mark(string step)
        {
            long now = _watch.ElapsedMilliseconds;
            _steps.Add((step, now - _last));
            _last = now;
        }
    }
}
