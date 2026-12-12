// ============================================================
// OpeningHoursTests.cs — OpenStreetMap açılış saatinin okunması
// İçindekiler:
//   - 24/7, kapalı, gün aralığı, öğle arası, gece yarısını geçen saat, resmî tatil (yok sayılır)
//   - Okunamayan biçim null döner (ekranda "kontrol ediniz" yazar)
//   - PlaceStore açılış saatlerini acilis-saatleri.tsv'den okur
// ============================================================
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class OpeningHoursTests
    {
        // 14 Aralık 2026 pazartesi
        private static DateTime Monday(int hour, int minute = 0) => new(2026, 12, 14, hour, minute, 0);

        [Fact]
        public void AlwaysOpen() => Assert.True(OpeningHours.IsOpen("24/7", Monday(3)));

        [Fact]
        public void NoHours_IsUnknown() => Assert.Null(OpeningHours.IsOpen(null, Monday(12)));

        [Fact]
        public void MuseumClosedOnMonday()
        {
            Assert.False(OpeningHours.IsOpen("Tu-Su 09:00-18:00", Monday(12)));
            Assert.True(OpeningHours.IsOpen("Tu-Su 09:00-18:00", Monday(12).AddDays(1)));
        }

        [Fact]
        public void LunchBreakIsClosed()
        {
            Assert.False(OpeningHours.IsOpen("Mo-Su 08:30-12:15, 14:00-16:45", Monday(13)));
            Assert.True(OpeningHours.IsOpen("Mo-Su 08:30-12:15, 14:00-16:45", Monday(15)));
        }

        [Fact]
        public void PastMidnightCountsForNextDay()
        {
            // Pazartesi 07:30'da açılıp salı 01:00'de kapanır
            Assert.True(OpeningHours.IsOpen("Mo-Sa 07:30-01:00", Monday(0, 30).AddDays(1)));
            Assert.False(OpeningHours.IsOpen("Mo-Sa 07:30-01:00", Monday(3)));
        }

        [Fact]
        public void LaterRuleOverridesEarlier() =>
            Assert.False(OpeningHours.IsOpen("Mo-Su 09:00-19:00; Mo off", Monday(12)));

        [Fact]
        public void PublicHolidayIsIgnored()
        {
            Assert.False(OpeningHours.IsOpen("Mo,PH off; Tu-Su 09:30-17:00", Monday(12)));
            Assert.True(OpeningHours.IsOpen("Tu-Su 09:00-17:00; PH off", Monday(12).AddDays(1)));
        }

        [Fact]
        public void UnreadableFormat_IsUnknown() =>
            Assert.Null(OpeningHours.IsOpen("sunrise-sunset", Monday(12)));

        [Fact]
        public void PlaceStore_ReadsHoursFile()
        {
            string csv = Path.GetTempFileName(), tsv = Path.GetTempFileName();
            try
            {
                File.WriteAllLines(csv, new[] { "Ad,Kategori,Durak,ZiyaretDk", "Ayasofya,Tarihi Yerler,Sultanahmet,60", "Gülhane Parkı,Parklar ve Doğa,Gülhane,45" });
                File.WriteAllLines(tsv, new[] { "Ad\tAcilisSaati", "Ayasofya\tMo-Su 09:00-19:30" });
                var store = new PlaceStore(csv, tsv);

                Assert.Equal("Mo-Su 09:00-19:30", store.Find("Ayasofya")!.OpeningHours);
                Assert.Null(store.Find("Gülhane Parkı")!.OpeningHours);
            }
            finally
            {
                File.Delete(csv);
                File.Delete(tsv);
            }
        }
    }
}
