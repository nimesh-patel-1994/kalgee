using System.Globalization;

using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Companies;

namespace Kalgee.Application.Platform;

/// <summary>Calendar dates and months of the platform figures, in the platform's time zone (the default of a company).</summary>
internal static class PlatformCalendar
{
    public const int MaxRangeDays = 366;

    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById(CompanyProfile.DefaultTimezone);

    public static DateOnly DateOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Zone).DateTime);

    public static DateTimeOffset StartOf(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    public static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>The first day of every month the range touches.</summary>
    public static IEnumerable<DateOnly> Months(DateOnly from, DateOnly to)
    {
        for (var month = MonthOf(from); month <= to; month = month.AddMonths(1))
        {
            yield return month;
        }
    }

    public static string Label(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>Both days included.</summary>
    public static void EnsureRange(DateOnly from, DateOnly to)
    {
        // The ends of the calendar are refused, so that the months around a range always exist.
        if (from.Year < 2000 || to.Year > 9000)
        {
            throw new ValidationFailedException("from", "The dates must be between the years 2000 and 9000.");
        }

        if (from > to)
        {
            throw new ValidationFailedException("from", "from must not be after to.");
        }

        if (to.DayNumber - from.DayNumber >= MaxRangeDays)
        {
            throw new ValidationFailedException("from", $"The date range must not be longer than {MaxRangeDays} days.");
        }
    }
}
