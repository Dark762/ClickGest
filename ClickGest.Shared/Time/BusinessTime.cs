using System.Globalization;

#if CLICKGEST_UI
namespace App.Shared.Services;
#else
namespace ClickGest.Shared.Time;
#endif

/// <summary>Calendario comercial de España peninsular; los instantes se conservan en UTC.</summary>
public static class BusinessTime
{
    public const string ZoneId = "Europe/Madrid";
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(ZoneId);
    private static readonly CultureInfo FormatCulture = CultureInfo.InvariantCulture;

    public static DateTimeOffset ToLocal(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone);
    public static DateTimeOffset ToLocal(DateTime instant) => ToLocal(new DateTimeOffset(
        instant.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(instant, DateTimeKind.Utc) : instant));
    public static string Format(DateTime instant, string format = "dd/MM/yyyy HH:mm") => ToLocal(instant).ToString(format, FormatCulture);
    public static string Format(DateTimeOffset instant, string format = "dd/MM/yyyy HH:mm") => ToLocal(instant).ToString(format, FormatCulture);
    public static DateTime Today => ToLocal(DateTimeOffset.UtcNow).Date;
    public static DateTimeOffset EndExclusiveUtc(DateTime inclusiveDate) => new(
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(inclusiveDate.Date.AddDays(1), DateTimeKind.Unspecified), Zone));
    public static DateTime LastValidDate(DateTimeOffset exclusiveExpiry) => ToLocal(exclusiveExpiry.AddTicks(-1)).Date;
}
