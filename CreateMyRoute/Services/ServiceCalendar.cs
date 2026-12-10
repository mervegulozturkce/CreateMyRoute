// ============================================================
// ServiceCalendar.cs — bir gün hangi tarifeyle (hafta içi / cumartesi / pazar) çalışılıyor
// İçindekiler:
//   - ServiceDay: tarife günü (İETT ve Şehir Hatları tarifelerindeki üç gün)
//   - Holiday: resmî tatil günü (Diyanet'in "Resmi Tatiller" listesi)
//   - ServiceDayInfo: bir günün tarifesi ve nereden geldiği (ekranda gösterilir)
//   - ServiceCalendar.Normal: haftanın gününe göre tarife
//   - ServiceCalendar.Bus: otobüs / metrobüs tarifesi (İETT'nin duyurusu, yoksa haftanın günü)
//   - ServiceCalendar.Ferry: vapur tarifesi (resmî tatil = pazar, yoksa haftanın günü)
// ============================================================
// Kurallar (kullanıcının kararı):
//   - İETT bayramlarda tarih tarih hangi tarifenin uygulanacağını duyuruyor (bayram çevresindeki iş günleri dahil:
//     Mayıs 2026'da 25–26 Mayıs Pazartesi–Salı cumartesi tarifesi). Duyuru varsa o, yoksa haftanın günü geçerli.
//   - Şehir Hatları tarifesi "Pazar ve resmî tatil günleri" diyor: tam gün resmî tatil pazar tarifesi sayılır.
//   - Arefe (yarım gün tatil) normal gün sayılır.
namespace CreateMyRoute.Services
{
    public enum ServiceDay { Weekday, Saturday, Sunday }

    // HalfDay: yarım gün tatil (arefe, 28 Ekim öğleden sonra)
    public record Holiday(DateTime Date, string Name, bool HalfDay);

    // Holiday: bugün tam gün resmî tatilse adı; Announced: tarife kurumun duyurusundan geldi
    public record ServiceDayInfo(ServiceDay Day, string? Holiday = null, bool Announced = false)
    {
        // Haftanın gününden farklı bir tarife mi uygulanıyor (ekranda belirtilir)
        public bool IsSpecial => Holiday != null || Announced;
    }

    public static class ServiceCalendar
    {
        public static ServiceDay Normal(DateTime date) => date.DayOfWeek switch
        {
            DayOfWeek.Saturday => ServiceDay.Saturday,
            DayOfWeek.Sunday => ServiceDay.Sunday,
            _ => ServiceDay.Weekday
        };

        // announced: İETT'nin duyurduğu günler (tarih → tarife)
        public static ServiceDayInfo Bus(DateTime date, IReadOnlyDictionary<DateTime, ServiceDay> announced) =>
            announced.TryGetValue(date.Date, out var day) && day != Normal(date)
                ? new ServiceDayInfo(day, Announced: true)
                : new ServiceDayInfo(Normal(date));

        public static ServiceDayInfo Ferry(DateTime date, IReadOnlyList<Holiday> holidays) =>
            holidays.FirstOrDefault(h => h.Date == date.Date && !h.HalfDay) is Holiday holiday
                ? new ServiceDayInfo(ServiceDay.Sunday, holiday.Name)
                : new ServiceDayInfo(Normal(date));
    }
}
