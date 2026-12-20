using Essence.Contracts;

namespace Essence.UI.Services;

/// <summary>Compared stations' average prices over the same time (<see cref="HistoryAverage.Means"/>).</summary>
/// <param name="Span">How long that time lasts: when every station with an average had a price.</param>
/// <param name="Cents">By station key; a station priced for too little of the period has none.</param>
public sealed record PeriodMeans(TimeSpan Span, IReadOnlyDictionary<string, decimal> Cents);

/// <summary>
/// Trailing, time-weighted averages of a station's prices, which show their trend under the daily rises: each price counts
/// for as long as it was posted, over the window before each moment, never after it.
/// </summary>
public static class HistoryAverage
{
    public static readonly TimeSpan Day = TimeSpan.FromDays(1);

    public static readonly TimeSpan Week = TimeSpan.FromDays(7);

    /// <summary>
    /// A compared station gets an average over the period when it had a price for at least this share of it: one priced for
    /// a few days would leave the others little time in common with it.
    /// </summary>
    public const double MeanCoverage = 0.75;

    /// <summary>The stations' averages are compared only over at least this share of the period, all priced at once.</summary>
    public const double CommonCoverage = 0.5;

    /// <summary>The line is drawn straight between two points when the average halfway differs from it by at most this.</summary>
    private const decimal ToleranceCents = 0.02m;

    /// <summary>How often a stretch of the line is halved to follow a curve: a 90-day chart's pixel is about 6 hours.</summary>
    private const int MaxRefinements = 10;

    /// <summary>
    /// The window of a period's averages: a day up to 30 days, which cancels a rise every night (Montréal's), a week beyond,
    /// which cancels a rise about every week (Gatineau's) and keeps 90 days readable.
    /// </summary>
    public static TimeSpan WindowFor(int days) => days > 30 ? Week : Day;

    /// <summary>
    /// The average of <paramref name="rows"/> (one fuel) over the <paramref name="window"/> before each moment of
    /// [<paramref name="from"/>, <paramref name="to"/>], as runs of points to draw straight between. Over a fully priced
    /// window the average only bends where a price starts or ends, or a window after: the line has a point at each bend, at
    /// both ends of the range, and where it starts and stops. While a gap is in the window the average curves, and the line
    /// has points enough there to stay within <see cref="ToleranceCents"/> of it.
    /// The rows must reach a window before <paramref name="from"/> for the line to start there. There's no average before a
    /// full window has passed since the first row (priced or not), nor where less than half the window has a price
    /// (unavailable, or not sold): the line breaks there. An open row (<c>ValidTo</c> null) runs to <paramref name="to"/>.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<PricePoint>> Runs(
        IEnumerable<PriceHistoryDto> rows, DateTimeOffset from, DateTimeOffset to, TimeSpan window)
    {
        var all = rows.ToList();
        if (to <= from || window <= TimeSpan.Zero || all.Count == 0)
        {
            return [];
        }

        var steps = HistorySeries.Steps(all, from - window, to);
        if (steps.Count == 0)
        {
            return [];
        }

        var area = new Area(steps, all.Min(r => r.ValidFrom), window);
        var moments = steps
            .SelectMany(s => new[] { s.From, s.To, s.From + window, s.To + window })
            .Append(from)
            .Append(to)
            .Where(t => t >= from && t <= to)
            .Distinct()
            .Order();

        var runs = new List<IReadOnlyList<PricePoint>>();
        var run = new List<PricePoint>();
        DateTimeOffset? previous = null;
        foreach (var time in moments)
        {
            var average = area.Average(time);
            var had = run.Count > 0;
            if (had != average.HasValue && previous is { } before)
            {
                // The line stops or starts between two moments, where half the window has prices: found to the second.
                var edge = area.Edge(before, time, stops: had);
                if (edge > before && edge < time)
                {
                    Add(new PricePoint(edge, area.Average(edge)!.Value));
                }

                if (had)
                {
                    Close();
                }
            }

            if (average is { } value)
            {
                Add(new PricePoint(time, value));
            }

            previous = time;
        }

        Close();
        return runs;

        // Between the run's last point and this one, the points the curve needs, then this one.
        void Add(PricePoint point)
        {
            if (run.Count > 0)
            {
                Refine(run[^1], point, MaxRefinements);
            }

            run.Add(point);
        }

        void Refine(PricePoint a, PricePoint b, int depth)
        {
            var middle = a.Time + (b.Time - a.Time) / 2;
            if (depth == 0 || middle <= a.Time || area.Average(middle) is not { } value
                || Math.Abs(value - (a.PriceCents + b.PriceCents) / 2) <= ToleranceCents)
            {
                return;
            }

            var point = new PricePoint(middle, value);
            Refine(a, point, depth - 1);
            run.Add(point);
            Refine(point, b, depth - 1);
        }

        // A lone point draws nothing.
        void Close()
        {
            if (run.Count > 1)
            {
                runs.Add(run);
            }

            run = [];
        }

    }

    /// <summary>
    /// The compared stations' average prices of <paramref name="fuel"/>, time-weighted, all over the same time: when each of
    /// them had a price, so that a station out of the fuel while prices were high isn't ranked cheaper for it. The period
    /// starts with the first price any of them had when the history is shorter than it. A station priced for less than
    /// <see cref="MeanCoverage"/> of the period has none, and when they had prices together for less than
    /// <see cref="CommonCoverage"/> of it, none has.
    /// </summary>
    public static PeriodMeans Means(IEnumerable<SeriesSource> stations, string fuel, DateTimeOffset from, DateTimeOffset to)
    {
        var none = new PeriodMeans(TimeSpan.Zero, new Dictionary<string, decimal>());
        var priced = stations
            .Select(s => (s.Key, Steps: HistorySeries.Steps(s.Rows.Where(r => string.Equals(r.Fuel, fuel, StringComparison.OrdinalIgnoreCase)), from, to)))
            .Where(s => s.Steps.Count > 0)
            .ToList();
        if (priced.Count == 0)
        {
            return none;
        }

        var period = to - priced.Min(s => s.Steps[0].From);
        var counted = priced.Where(s => Length(Intervals(s.Steps)) >= period * MeanCoverage).ToList();
        if (counted.Count == 0)
        {
            return none;
        }

        var common = counted.Skip(1).Aggregate(Intervals(counted[0].Steps), (shared, s) => Intersect(shared, Intervals(s.Steps)));
        var span = Length(common);
        if (span <= TimeSpan.Zero || span < period * CommonCoverage)
        {
            return none;
        }

        var cents = counted.ToDictionary(s => s.Key, s => Math.Round(AreaWithin(s.Steps, common) / Seconds(span), 2));
        return new PeriodMeans(span, cents);
    }

    /// <summary>The time a station had a price, as merged, ordered stretches.</summary>
    private static List<(DateTimeOffset From, DateTimeOffset To)> Intervals(List<PriceStep> steps)
    {
        var intervals = new List<(DateTimeOffset From, DateTimeOffset To)>();
        foreach (var step in steps)
        {
            if (intervals.Count > 0 && intervals[^1].To >= step.From)
            {
                intervals[^1] = (intervals[^1].From, step.To > intervals[^1].To ? step.To : intervals[^1].To);
            }
            else
            {
                intervals.Add((step.From, step.To));
            }
        }

        return intervals;
    }

    private static List<(DateTimeOffset From, DateTimeOffset To)> Intersect(
        List<(DateTimeOffset From, DateTimeOffset To)> a, List<(DateTimeOffset From, DateTimeOffset To)> b)
    {
        var both = new List<(DateTimeOffset From, DateTimeOffset To)>();
        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
        {
            var start = a[i].From > b[j].From ? a[i].From : b[j].From;
            var end = a[i].To < b[j].To ? a[i].To : b[j].To;
            if (start < end)
            {
                both.Add((start, end));
            }

            if (a[i].To < b[j].To)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return both;
    }

    private static TimeSpan Length(List<(DateTimeOffset From, DateTimeOffset To)> intervals) =>
        intervals.Aggregate(TimeSpan.Zero, (sum, i) => sum + (i.To - i.From));

    /// <summary>The price times the seconds, over the parts of <paramref name="steps"/> within <paramref name="intervals"/>.</summary>
    private static decimal AreaWithin(List<PriceStep> steps, List<(DateTimeOffset From, DateTimeOffset To)> intervals)
    {
        decimal area = 0;
        var j = 0;
        foreach (var step in steps)
        {
            while (j < intervals.Count && intervals[j].To <= step.From)
            {
                j++;
            }

            for (var k = j; k < intervals.Count && intervals[k].From < step.To; k++)
            {
                var start = step.From > intervals[k].From ? step.From : intervals[k].From;
                var end = step.To < intervals[k].To ? step.To : intervals[k].To;
                if (end > start)
                {
                    area += Seconds(end - start) * step.PriceCents;
                }
            }
        }

        return area;
    }

    private static decimal Seconds(TimeSpan span) => (decimal)span.TotalSeconds;

    /// <summary>The prices' area under the line and the time priced, from the first step up to any moment, in seconds.</summary>
    private sealed class Area
    {
        private readonly List<PriceStep> _steps;

        /// <summary>The first row's start, priced or not: before a window has passed since, the average isn't known.</summary>
        private readonly DateTimeOffset _first;

        private readonly TimeSpan _window;

        /// <summary>Before step k: the area and the time priced.</summary>
        private readonly (decimal Area, decimal Priced)[] _before;

        public Area(List<PriceStep> steps, DateTimeOffset first, TimeSpan window)
        {
            _steps = steps;
            _first = first;
            _window = window;
            _before = new (decimal, decimal)[steps.Count];
            for (var k = 1; k < steps.Count; k++)
            {
                var (previous, length) = (_before[k - 1], Seconds(steps[k - 1].To - steps[k - 1].From));
                _before[k] = (previous.Area + length * steps[k - 1].PriceCents, previous.Priced + length);
            }
        }

        /// <summary>The average over [time - window, time], rounded to the hundredth; null without a full window or half of it priced.</summary>
        public decimal? Average(DateTimeOffset time)
        {
            if (time - _window < _first)
            {
                return null;
            }

            var (area, priced) = UpTo(time);
            var (areaBefore, pricedBefore) = UpTo(time - _window);
            var covered = priced - pricedBefore;
            return covered <= 0 || covered * 2 < Seconds(_window) ? null : Math.Round((area - areaBefore) / covered, 2);
        }

        /// <summary>
        /// Between <paramref name="before"/> and <paramref name="after"/>, where the average stops (the last second it has
        /// one) or starts (the first): the time priced in the window changes steadily between two moments of the line.
        /// </summary>
        public DateTimeOffset Edge(DateTimeOffset before, DateTimeOffset after, bool stops)
        {
            // Whole seconds from before, and at least one, so it always moves: the prices' times have fractions of seconds.
            var (low, high) = (before, after);
            while (high - low > TimeSpan.FromSeconds(1))
            {
                var middle = low + TimeSpan.FromSeconds(Math.Max(1, Math.Floor((high - low).TotalSeconds / 2)));
                if (Average(middle).HasValue == stops)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            return stops ? low : high;
        }

        private (decimal Area, decimal Priced) UpTo(DateTimeOffset time)
        {
            // The last step starting at or before time.
            int low = 0, high = _steps.Count - 1, found = -1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                if (_steps[middle].From <= time)
                {
                    found = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            if (found < 0)
            {
                return (0, 0);
            }

            var step = _steps[found];
            var length = Seconds((time < step.To ? time : step.To) - step.From);
            return (_before[found].Area + length * step.PriceCents, _before[found].Priced + length);
        }
    }
}
