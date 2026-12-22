using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WatchedFilmsTracker.Source.Models;

/// <summary>One format for entering and interpreting dates throughout a collection.</summary>
public sealed class DateSettings
{
    public const string DefaultFormat = "dd/MM/yyyy";

    public static IReadOnlyList<string> Formats { get; } = Array.AsReadOnly(new[]
    {
        DefaultFormat, "MM/dd/yyyy", "yyyy-MM-dd", "dd.MM.yyyy", "dd-MM-yyyy", "MM-dd-yyyy",
        "yyyy/MM/dd", "d/M/yyyy", "M/d/yyyy", "dd MMM yyyy", "MMM d, yyyy", "ddMMyyyy", "yyyyMMdd"
    });

    public string Format
    {
        get;
        set => field = Formats.Contains(value) ? value : DefaultFormat;
    } = DefaultFormat;

    public bool DefaultDateIsToday { get; set; } = true;

    [JsonExtensionData] public Dictionary<string, JsonElement>? AdditionalProperties { get; set; }

    public string FormatDate(DateTime date)
    {
        return date.ToString(Format, CultureInfo.InvariantCulture);
    }

    internal static string Example(string format)
    {
        return new DateTime(2026, 4, 23).ToString(format, CultureInfo.InvariantCulture);
    }

    public DateTime? ParseDate(string? value)
    {
        return DateTime.TryParseExact(value?.Trim(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None,
            out var date)
            ? date
            : null;
    }
}