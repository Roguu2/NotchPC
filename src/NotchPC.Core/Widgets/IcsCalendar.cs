using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace NotchPC.Core.Widgets;

public sealed record CalendarEvent(string Title, DateTime StartLocal, DateTime EndLocal, bool AllDay);

/// <summary>Reads an iCalendar feed (e.g. Google Calendar's secret iCal address), including recurring events.</summary>
public static class IcsCalendar
{
    /// <summary>
    /// Events overlapping [<paramref name="fromLocal"/>, <paramref name="fromLocal"/> + <paramref name="horizon"/>),
    /// sorted by start, in the given local time zone. Cancelled events are skipped.
    /// </summary>
    /// <exception cref="FormatException">The text is not a valid iCalendar file.</exception>
    public static IReadOnlyList<CalendarEvent> Upcoming(string ics, DateTime fromLocal, TimeSpan horizon, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        Calendar? calendar;
        try
        {
            calendar = Calendar.Load(ics);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FormatException("Not a valid iCalendar file", ex);
        }

        if (calendar is null)
        {
            throw new FormatException("Not a valid iCalendar file");
        }

        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromLocal, DateTimeKind.Unspecified), zone);
        var toUtc = fromUtc + horizon;
        // Start a day earlier so events that began before "from" but are still running are included.
        var searchStart = new CalDateTime(fromUtc.AddDays(-1), CalDateTime.UtcTzId);

        var result = new List<CalendarEvent>();
        foreach (var ev in calendar.Events)
        {
            if (string.Equals(ev.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var occurrence in ev.GetOccurrences(searchStart))
            {
                var period = occurrence.Period;
                var allDay = !period.StartTime.HasTime;
                var (startUtc, endUtc) = allDay
                    ? AllDayBounds(period, zone)
                    : (period.StartTime.AsUtc, (period.EffectiveEndTime ?? period.StartTime.Add(Duration.FromHours(1))).AsUtc);

                if (startUtc >= toUtc)
                {
                    break; // occurrences come in order
                }

                if (endUtc <= fromUtc)
                {
                    continue;
                }

                result.Add(new CalendarEvent(
                    string.IsNullOrWhiteSpace(ev.Summary) ? "—" : ev.Summary.Trim(),
                    TimeZoneInfo.ConvertTimeFromUtc(startUtc, zone),
                    TimeZoneInfo.ConvertTimeFromUtc(endUtc, zone),
                    allDay));
            }
        }

        return result.OrderBy(e => e.StartLocal).ThenBy(e => e.Title, StringComparer.CurrentCulture).ToList();
    }

    /// <summary>The next event that has not ended yet; timed events win over all-day ones on the same day.</summary>
    public static CalendarEvent? Next(IReadOnlyList<CalendarEvent> events, DateTime nowLocal)
    {
        ArgumentNullException.ThrowIfNull(events);
        return events
            .Where(e => e.EndLocal > nowLocal)
            .OrderBy(e => e.AllDay ? e.StartLocal.Date.AddDays(1).AddTicks(-1) : e.StartLocal)
            .FirstOrDefault();
    }

    /// <summary>webcal:// links (some calendar apps) are plain https.</summary>
    public static Uri? NormalizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var trimmed = url.Trim();
        if (trimmed.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed["webcal://".Length..];
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }

    private static (DateTime StartUtc, DateTime EndUtc) AllDayBounds(Period period, TimeZoneInfo zone)
    {
        // All-day events are dates, not instants: they span local midnight to midnight.
        var startDate = period.StartTime.Date.ToDateTime(TimeOnly.MinValue);
        var endDate = period.EffectiveEndTime is { } end ? end.Date.ToDateTime(TimeOnly.MinValue) : startDate.AddDays(1);
        if (endDate <= startDate)
        {
            endDate = startDate.AddDays(1);
        }

        return (TimeZoneInfo.ConvertTimeToUtc(startDate, zone), TimeZoneInfo.ConvertTimeToUtc(endDate, zone));
    }
}
