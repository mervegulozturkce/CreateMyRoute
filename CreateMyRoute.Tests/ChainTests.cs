// ============================================================
// ChainTests.cs — zincir şubeleri gezi önerisinde
// İçindekiler:
//   - Bir zincirin yalnızca yola en yakın şubesi önerilir, zincir olmayan yerler kalır
//   - yerler.csv'deki 5. sütun (Zincir) ve 6. sütun (Ilce) okunur, boşsa null
//   - Label: ekranda "Ad (İlçe)"
// ============================================================
using CreateMyRoute.Models;
using CreateMyRoute.Services;

namespace CreateMyRoute.Tests
{
    public class ChainTests
    {
        private static PlaceCandidate Candidate(string name, string? chain, int detour) =>
            new(new Place { Name = name, Category = "Tatlıcılar", Stop = "A", VisitMinutes = 30, Chain = chain }, detour);

        [Fact]
        public void OneBranchPerChain_KeepsNearestBranchAndOtherPlaces()
        {
            var sorted = new[]
            {
                Candidate("Mado (Kadıköy)", "Mado", 1),
                Candidate("Baylan Pastanesi", null, 2),
                Candidate("Mado (Üsküdar)", "Mado", 3),
                Candidate("Faruk Güllüoğlu (Kadıköy)", "Faruk Güllüoğlu", 4),
                Candidate("İnci Pastanesi", null, 5)
            };

            var names = TourPlanner.OneBranchPerChain(sorted).Select(c => c.Place.Name).ToList();

            Assert.Equal(new[] { "Mado (Kadıköy)", "Baylan Pastanesi", "Faruk Güllüoğlu (Kadıköy)", "İnci Pastanesi" }, names);
        }

        [Theory]
        [InlineData("Ayasofya", "Fatih", "Ayasofya (Fatih)")]
        [InlineData("Mado (Bebek)", "Beşiktaş", "Mado (Bebek, Beşiktaş)")]
        [InlineData("Mado (Kadıköy)", "Kadıköy", "Mado (Kadıköy)")]
        [InlineData("Ayasofya", null, "Ayasofya")]
        public void Label_AddsDistrict(string name, string? district, string expected) =>
            Assert.Equal(expected, new Place { Name = name, District = district }.Label);

        [Fact]
        public void PlaceStore_ReadsOptionalChainColumn()
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "Ad,Kategori,Durak,ZiyaretDk,Zincir",
                    "Mado (Kadıköy),Tatlıcılar,Kadıköy,30,Mado,Kadıköy",
                    "Baylan Pastanesi,Tatlıcılar,Kadıköy,30",
                    "İnci Pastanesi,Tatlıcılar,Taksim,30,"
                });
                var store = new PlaceStore(path);

                Assert.Equal("Mado", store.Find("Mado (Kadıköy)")!.Chain);
                Assert.Equal("Kadıköy", store.Find("Mado (Kadıköy)")!.District);
                Assert.Null(store.Find("Baylan Pastanesi")!.District);
                Assert.Null(store.Find("Baylan Pastanesi")!.Chain);
                Assert.Null(store.Find("İnci Pastanesi")!.Chain);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
