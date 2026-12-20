using System.Globalization;
using System.Text;
using Essence.Contracts;

namespace Essence.UI.Services;

/// <summary>A price held from <see cref="From"/> to <see cref="To"/> (exclusive).</summary>
public sealed record PriceStep(DateTimeOffset From, DateTimeOffset To, decimal PriceCents);

/// <summary>
/// One line of the chart, in time order: the prices of a fuel, or of one fuel at a station when comparing stations.
/// Time not covered by a step is a gap (unavailable or not sold).
/// </summary>
/// <param name="Key">Identifies the series (the fuel, or the station id), e.g. to highlight it.</param>
/// <param name="Label">Shown in the chart's readout.</param>
/// <param name="Color">Index in the chart's palette.</param>
public sealed record PriceSeries(string Key, string Label, int Color, IReadOnlyList<PriceStep> Steps)
{
    public PriceStep? At(DateTimeOffset time) => Steps.FirstOrDefault(s => s.From <= time && time < s.To);
}

/// <summary>A moment of an average's line: the average over the window up to <see cref="Time"/>.</summary>
public sealed record PricePoint(DateTimeOffset Time, decimal PriceCents);

/// <summary>
/// A smooth line drawn with the stepped ones: the trailing average of a series (<see cref="HistoryAverage"/>), straight between
/// its points, which follow its bends and curves. Between two runs of points the average isn't known (a gap in the prices).
/// </summary>
/// <param name="Key">The key of the series it averages: the fuel, or the station id when comparing.</param>
/// <param name="Label">Shown in the chart's readout ("24 h avg").</param>
/// <param name="Color">Index in the chart's palette, the series'.</param>
public sealed record PriceCurve(string Key, string Label, int Color, IReadOnlyList<IReadOnlyList<PricePoint>> Runs)
{
    /// <summary>The average at <paramref name="time"/>, between the points around it; null outside the runs.</summary>
    public decimal? At(DateTimeOffset time)
    {
        foreach (var run in Runs)
        {
            if (time < run[0].Time || time > run[^1].Time)
            {
                continue;
            }

            var after = 1;
            while (run[after].Time < time)
            {
                after++;
            }

            var (a, b) = (run[after - 1], run[after]);
            var share = (decimal)((time - a.Time) / (b.Time - a.Time));
            return a.PriceCents + (b.PriceCents - a.PriceCents) * share;
        }

        return null;
    }
}

/// <param name="Series">The stepped lines: the prices.</param>
public sealed record PriceChartData(DateTimeOffset From, DateTimeOffset To, IReadOnlyList<PriceSeries> Series)
{
    /// <summary>The smooth lines: averages, drawn over the prices or, when comparing, in their place.</summary>
    public IReadOnlyList<PriceCurve> Curves { get; init; } = [];

    public bool IsEmpty => Series.Count == 0 && Curves.Count == 0;

    /// <summary>The lowest price, counting a line drawn as its average alone (when comparing) by its average.</summary>
    public decimal MinPrice => LineValues.Min();

    /// <summary>The highest price, counting a line drawn as its average alone (when comparing) by its average.</summary>
    public decimal MaxPrice => LineValues.Max();

    /// <summary>The value of the line keyed <paramref name="key"/> at <paramref name="time"/>: its price, or its average.</summary>
    public decimal? At(string key, DateTimeOffset time) =>
        Series.FirstOrDefault(s => s.Key == key) is { } series
            ? series.At(time)?.PriceCents
            : Curves.FirstOrDefault(c => c.Key == key)?.At(time);

    /// <summary>Every price and average drawn: the y axis holds them all.</summary>
    internal IEnumerable<decimal> DrawnPrices => Series.SelectMany(s => s.Steps).Select(s => s.PriceCents).Concat(CurvePrices);

    private IEnumerable<decimal> CurvePrices => Curves.SelectMany(c => c.Runs).SelectMany(r => r).Select(p => p.PriceCents);

    /// <summary>The prices, and the averages of lines without prices: an average over its own prices isn't a low or a high.</summary>
    private IEnumerable<decimal> LineValues =>
        Series.SelectMany(s => s.Steps).Select(s => s.PriceCents)
            .Concat(Curves.Where(c => Series.All(s => s.Key != c.Key)).SelectMany(c => c.Runs).SelectMany(r => r).Select(p => p.PriceCents));
}

/// <summary>The history of one station, to compare with others: its rows and how its line looks.</summary>
public sealed record SeriesSource(string Key, string Label, int Color, IEnumerable<PriceHistoryDto> Rows);

public static class HistorySeries
{
    /// <summary>
    /// Turns history rows into one series per fuel over [from, to). Rows are clamped to the range, a row still open
    /// (<c>ValidTo</c> null) runs to <paramref name="to"/>, unavailable rows become gaps, and consecutive steps at the
    /// same price are merged. Known fuels come first, in <see cref="Fuels.All"/> order.
    /// When the history starts after <paramref name="from"/> (a station first seen recently), the chart starts with it,
    /// so the data isn't squeezed against the right edge.
    /// </summary>
    public static PriceChartData Build(IEnumerable<PriceHistoryDto> rows, DateTimeOffset from, DateTimeOffset to)
    {
        var series = rows
            .GroupBy(r => r.Fuel, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => Fuels.IndexOf(g.Key))
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PriceSeries(g.Key, g.Key, Fuels.IndexOf(g.Key), Steps(g, from, to)))
            .Where(s => s.Steps.Count > 0)
            .ToList();
        return Chart(series, from, to);
    }

    /// <summary>
    /// One series per station for <paramref name="fuel"/>, built like <see cref="Build"/>, in the order given.
    /// Stations without that fuel in the range are left out.
    /// </summary>
    public static PriceChartData Compare(IEnumerable<SeriesSource> stations, string fuel, DateTimeOffset from, DateTimeOffset to)
    {
        var series = stations
            .Select(s => new PriceSeries(
                s.Key, s.Label, s.Color, Steps(s.Rows.Where(r => string.Equals(r.Fuel, fuel, StringComparison.OrdinalIgnoreCase)), from, to)))
            .Where(s => s.Steps.Count > 0)
            .ToList();
        return Chart(series, from, to);
    }

    /// <summary>
    /// One average per station for <paramref name="fuel"/>, in place of its prices (<see cref="HistoryAverage"/>), in the order
    /// given. The rows may start before <paramref name="from"/>: the window before it makes its first averages. A station
    /// without an average in the range, newer than the window, is drawn by its prices; one without prices is left out. The
    /// chart starts with the first line.
    /// </summary>
    public static PriceChartData CompareAverages(
        IEnumerable<SeriesSource> stations, string fuel, DateTimeOffset from, DateTimeOffset to, TimeSpan window, string label)
    {
        var curves = new List<PriceCurve>();
        var series = new List<PriceSeries>();
        foreach (var station in stations)
        {
            if (Average(station.Key, label, station.Color, station.Rows, fuel, from, to, window) is { } curve)
            {
                curves.Add(curve);
            }
            else if (Steps(OfFuel(station.Rows, fuel), from, to) is { Count: > 0 } steps)
            {
                series.Add(new PriceSeries(station.Key, station.Label, station.Color, steps));
            }
        }

        var starts = curves.Select(c => c.Runs[0][0].Time).Concat(series.Select(s => s.Steps[0].From)).ToList();
        return new PriceChartData(starts.Count == 0 ? from : starts.Min(), to, series) { Curves = curves };
    }

    /// <summary>
    /// The trailing average of <paramref name="fuel"/>'s prices in <paramref name="rows"/> over [from, to]
    /// (<see cref="HistoryAverage.Runs"/>), as a line keyed <paramref name="key"/>; null when it has no average there.
    /// </summary>
    public static PriceCurve? Average(
        string key, string label, int color, IEnumerable<PriceHistoryDto> rows, string fuel, DateTimeOffset from, DateTimeOffset to,
        TimeSpan window)
    {
        var runs = HistoryAverage.Runs(OfFuel(rows, fuel), from, to, window);
        return runs.Count == 0 ? null : new PriceCurve(key, label, color, runs);
    }

    /// <summary>
    /// <paramref name="chart"/> with the average of its line keyed <paramref name="key"/> drawn over it, from the rows of that
    /// fuel (which may start a window before the chart); the chart as it is when there's none.
    /// </summary>
    public static PriceChartData WithAverage(
        PriceChartData chart, string key, IEnumerable<PriceHistoryDto> rows, TimeSpan window, string label)
    {
        var series = chart.Series.FirstOrDefault(s => s.Key == key);
        return series is not null && Average(key, label, series.Color, rows, key, chart.From, chart.To, window) is { } curve
            ? chart with { Curves = [curve] }
            : chart;
    }

    /// <summary>The lines of <paramref name="chart"/> that <paramref name="keep"/> accepts, starting with the first of them.</summary>
    public static PriceChartData Only(PriceChartData chart, Func<PriceSeries, bool> keep) =>
        Chart(chart.Series.Where(keep).ToList(), chart.From, chart.To);

    /// <summary>The current price of <paramref name="fuel"/>: the row still open, or null when the station doesn't list it.</summary>
    public static CurrentPriceDto? Current(IEnumerable<PriceHistoryDto> rows, string fuel) =>
        rows
            .Where(r => r.ValidTo is null && string.Equals(r.Fuel, fuel, StringComparison.OrdinalIgnoreCase))
            .Select(r => new CurrentPriceDto(r.Fuel, r.PriceCents, r.IsAvailable, r.ValidFrom))
            .FirstOrDefault();

    private static PriceChartData Chart(List<PriceSeries> series, DateTimeOffset from, DateTimeOffset to)
    {
        var start = series.Count == 0 ? from : series.Min(s => s.Steps[0].From);
        return new PriceChartData(start, to, series);
    }

    private static IEnumerable<PriceHistoryDto> OfFuel(IEnumerable<PriceHistoryDto> rows, string fuel) =>
        rows.Where(r => string.Equals(r.Fuel, fuel, StringComparison.OrdinalIgnoreCase));

    /// <summary>The priced rows clamped to [from, to), in time order, with contiguous steps at the same price merged.</summary>
    internal static List<PriceStep> Steps(IEnumerable<PriceHistoryDto> rows, DateTimeOffset from, DateTimeOffset to)
    {
        var steps = rows
            .Where(r => r is { IsAvailable: true, PriceCents: not null })
            .Select(r => new PriceStep(Max(r.ValidFrom, from), Min(r.ValidTo ?? to, to), r.PriceCents!.Value))
            .Where(s => s.From < s.To)
            .OrderBy(s => s.From);

        var merged = new List<PriceStep>();
        foreach (var step in steps)
        {
            if (merged.Count > 0 && merged[^1] is var last && last.To == step.From && last.PriceCents == step.PriceCents)
            {
                merged[^1] = last with { To = step.To };
            }
            else
            {
                merged.Add(step);
            }
        }

        return merged;
    }

    /// <summary>
    /// The area's lowest and median prices over the last 24 hours (<see cref="PriceTrends.Last24h"/>), for the trends card's
    /// line: each sample holds until the next, the last until <paramref name="asOf"/>, and a gap in the data is a gap. A
    /// series without any price is left out.
    /// </summary>
    public static PriceChartData Area(AreaSeries series, DateTimeOffset asOf)
    {
        var step = TimeSpan.FromMinutes(series.StepMinutes);
        IReadOnlyList<PriceStep> Steps(IReadOnlyList<decimal?> samples)
        {
            var steps = new List<PriceStep>();
            for (var k = 0; k < samples.Count; k++)
            {
                var from = series.From + k * step;
                var to = Min(from + step, asOf);
                if (samples[k] is not { } price || to <= from)
                {
                    continue;
                }

                if (steps.Count > 0 && steps[^1].To == from && steps[^1].PriceCents == price)
                {
                    steps[^1] = steps[^1] with { To = to };
                }
                else
                {
                    steps.Add(new PriceStep(from, to, price));
                }
            }

            return steps;
        }

        PriceSeries[] all =
        [
            new("median", "median", 1, Steps(series.MedianCents)),
            new("lowest", "lowest", 0, Steps(series.LowestCents)),
        ];
        return new PriceChartData(series.From, Max(asOf, series.From.AddMinutes(1)), [.. all.Where(s => s.Steps.Count > 0)]);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}

/// <summary>Maps chart data to SVG coordinates: time on x over the whole range, price on y with some headroom.</summary>
public sealed class ChartScale
{
    /// <summary>The y axis spans at least this many cents, so a flat line doesn't fill the chart top to bottom.</summary>
    private const decimal MinSpanCents = 4;

    private readonly PriceChartData _data;
    private readonly double _width;
    private readonly double _top;
    private readonly double _plotHeight;

    /// <summary>The moments the pointer stops at, in time order (<see cref="NearestChange"/>).</summary>
    private readonly DateTimeOffset[] _changes = [];

    public ChartScale(PriceChartData data, double width, double height, double padTop, double padBottom)
    {
        _data = data;
        _width = width;
        _top = padTop;
        _plotHeight = height - padTop - padBottom;
        if (data.IsEmpty)
        {
            (YMin, YMax) = (0, 1);
            return;
        }

        // Prices and averages alike: an average can come from before the chart, outside its prices.
        var drawn = data.DrawnPrices.ToList();
        var (min, max) = (drawn.Min(), drawn.Max());
        var span = Math.Max(max - min, MinSpanCents);
        var middle = (min + max) / 2;
        (YMin, YMax) = (Math.Floor(middle - span * 0.6m), Math.Ceiling(middle + span * 0.6m));

        // The right edge is the latest price, just short of To: a step ends there, so At would find no price. An average
        // changes at each of its points, where it bends.
        _changes =
        [
            .. data.Series
                .SelectMany(s => s.Steps)
                .SelectMany(s => new[] { s.From, s.To })
                .Concat(data.Curves.SelectMany(c => c.Runs).SelectMany(r => r).Select(p => p.Time))
                .Where(t => t < data.To)
                .Append(data.To.AddTicks(-1))
                .Distinct()
                .Order(),
        ];
    }

    public decimal YMin { get; }

    public decimal YMax { get; }

    public double X(DateTimeOffset time) =>
        (time - _data.From).TotalSeconds / (_data.To - _data.From).TotalSeconds * _width;

    public double Y(decimal priceCents) => _top + (double)((YMax - priceCents) / (YMax - YMin)) * _plotHeight;

    /// <summary>
    /// The moment to show at <paramref name="share"/> of the width: the closest time a line changes, the earlier one when
    /// it's halfway, or the right edge. Null without lines.
    /// </summary>
    public DateTimeOffset? NearestChange(double share)
    {
        if (_changes.Length == 0)
        {
            return null;
        }

        var time = _data.From + (_data.To - _data.From) * Math.Clamp(share, 0, 1);
        var index = Array.BinarySearch(_changes, time);
        if (index >= 0)
        {
            return _changes[index];
        }

        var after = ~index;
        if (after == 0)
        {
            return _changes[0];
        }

        if (after == _changes.Length)
        {
            return _changes[^1];
        }

        var (previous, next) = (_changes[after - 1], _changes[after]);
        return time - previous <= next - time ? previous : next;
    }

    /// <summary>SVG path of a stepped line: horizontal runs, joined vertically when a step starts where the previous one ends.</summary>
    public string Path(PriceSeries series)
    {
        var path = new StringBuilder();
        PriceStep? previous = null;
        foreach (var step in series.Steps)
        {
            var y = Y(step.PriceCents);
            if (previous is not null && previous.To == step.From)
            {
                path.Append(CultureInfo.InvariantCulture, $"V{y:0.##}");
            }
            else
            {
                path.Append(CultureInfo.InvariantCulture, $"M{X(step.From):0.##} {y:0.##}");
            }

            path.Append(CultureInfo.InvariantCulture, $"H{X(step.To):0.##}");
            previous = step;
        }

        return path.ToString();
    }

    /// <summary>SVG path of an average: straight from point to point, broken between runs.</summary>
    public string Path(PriceCurve curve)
    {
        var path = new StringBuilder();
        foreach (var run in curve.Runs)
        {
            for (var k = 0; k < run.Count; k++)
            {
                path.Append(CultureInfo.InvariantCulture, $"{(k == 0 ? 'M' : 'L')}{X(run[k].Time):0.##} {Y(run[k].PriceCents):0.##}");
            }
        }

        return path.ToString();
    }
}
