using Essence.Contracts;
using Essence.UI.Services;

namespace Essence.UI.Tests;

public class HistoryAverageTests
{
    private static readonly DateTimeOffset From = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = From.AddDays(10);
    private static readonly TimeSpan Day = HistoryAverage.Day;

    [Theory]
    [InlineData(7, 1)]
    [InlineData(30, 1)]
    [InlineData(90, 7)]
    public void The_window_is_a_day_up_to_30_days_and_a_week_beyond(int days, int windowDays)
    {
        Assert.Equal(TimeSpan.FromDays(windowDays), HistoryAverage.WindowFor(days));
    }

    [Fact]
    public void A_steady_price_is_its_own_average_from_the_start_with_a_point_at_each_end()
    {
        var runs = HistoryAverage.Runs([Row(160m, From.AddDays(-3), null)], From, To, Day);

        var run = Assert.Single(runs);
        Assert.Equal([new PricePoint(From, 160m), new PricePoint(To, 160m)], run);
    }

    [Fact]
    public void A_rise_every_night_averages_to_its_daily_mean()
    {
        // 150 from midnight to noon, 160 from noon to midnight, every day.
        var rows = Enumerable.Range(-1, 11)
            .SelectMany(d => new[]
            {
                Row(150m, From.AddDays(d), From.AddDays(d).AddHours(12)),
                Row(160m, From.AddDays(d).AddHours(12), From.AddDays(d + 1)),
            })
            .ToList();

        var curve = new PriceCurve("Régulier", "24 h avg", 0, HistoryAverage.Runs(rows, From, To, Day));

        Assert.All(Assert.Single(curve.Runs), p => Assert.InRange(p.PriceCents, 150m, 160m));
        Assert.Equal(155m, curve.At(From.AddDays(3)));
        Assert.Equal(155m, curve.At(From.AddDays(3).AddHours(12)));
        // Six hours past noon: the day's last 18 hours hold 6 h at 160, 12 h at 150, and 6 h more at 160.
        Assert.Equal(155m, curve.At(From.AddDays(3).AddHours(18)));
    }

    [Fact]
    public void The_line_is_exact_between_its_points_while_the_window_is_priced()
    {
        // Prices that change at uneven times, through the range and before it.
        var rows = new List<PriceHistoryDto>();
        var at = From.AddDays(-2);
        decimal[] prices = [161.9m, 155.9m, 158.9m, 166.9m, 159.9m, 157.9m, 163.9m, 154.9m];
        for (var k = 0; at < To; k++)
        {
            var next = at.AddMinutes(317 + (k * 211 % 900));
            rows.Add(Row(prices[k % prices.Length], at, next));
            at = next;
        }

        var curve = new PriceCurve("Régulier", "24 h avg", 0, HistoryAverage.Runs(rows, From, To, Day));

        for (var t = From; t <= To; t = t.AddMinutes(97))
        {
            var expected = BruteForce(rows, t, Day);
            Assert.InRange(curve.At(t)!.Value, expected - 0.01m, expected + 0.01m);
        }
    }

    [Fact]
    public void The_line_follows_the_curve_while_a_gap_is_in_the_window()
    {
        // 150 for days, 190 for 8 hours, unavailable for 10, then 150: the average curves while the gap passes through.
        var rows = new List<PriceHistoryDto>
        {
            Row(150m, From.AddDays(-2), From.AddDays(3)),
            Row(190m, From.AddDays(3), From.AddDays(3).AddHours(8)),
            new("Régulier", null, false, From.AddDays(3).AddHours(8), From.AddDays(3).AddHours(18)),
            Row(150m, From.AddDays(3).AddHours(18), To),
        };

        var curve = new PriceCurve("Régulier", "", 0, HistoryAverage.Runs(rows, From, To, Day));

        for (var t = From; t <= To; t = t.AddMinutes(17))
        {
            var expected = BruteForce(rows.Where(r => r.IsAvailable).ToList(), t, Day);
            Assert.InRange(curve.At(t)!.Value, expected - 0.03m, expected + 0.03m);
        }
    }

    [Fact]
    public void An_unavailable_stretch_before_the_window_doesn_t_make_the_station_new()
    {
        // Priced for months, but not over [From - 25 h, From - 23 h): at From, 23 of the 24 hours are priced.
        var rows = new[]
        {
            Row(160m, From.AddDays(-200), From.AddHours(-25)),
            new PriceHistoryDto("Régulier", null, false, From.AddHours(-25), From.AddHours(-23)),
            Row(160m, From.AddHours(-23), null),
        };

        Assert.Equal(new PricePoint(From, 160m), Assert.Single(HistoryAverage.Runs(rows, From, To, Day))[0]);
    }

    [Fact]
    public void There_s_no_average_before_a_full_window_since_the_first_price()
    {
        var runs = HistoryAverage.Runs([Row(160m, From.AddHours(2), null)], From, To, Day);

        Assert.Equal(From.AddHours(26), Assert.Single(runs)[0].Time);
    }

    [Fact]
    public void Prices_before_the_range_make_its_first_averages()
    {
        var runs = HistoryAverage.Runs([Row(170m, From.AddDays(-2), From), Row(150m, From, null)], From, To, Day);

        var run = Assert.Single(runs);
        Assert.Equal(new PricePoint(From, 170m), run[0]);
        Assert.Equal(new PricePoint(From.AddDays(1), 150m), run[1]);
    }

    [Fact]
    public void A_short_gap_is_left_out_of_the_average()
    {
        // Unavailable for 6 hours: the window's other 18 hours make the average.
        var rows = new[]
        {
            Row(160m, From.AddDays(-2), From.AddDays(2)),
            new PriceHistoryDto("Régulier", null, false, From.AddDays(2), From.AddDays(2).AddHours(6)),
            Row(150m, From.AddDays(2).AddHours(6), null),
        };

        var curve = new PriceCurve("Régulier", "", 0, HistoryAverage.Runs(rows, From, To, Day));

        Assert.Single(curve.Runs);
        // (12 h × 160 + 6 h × 150) / 18 h
        Assert.InRange(curve.At(From.AddDays(2).AddHours(12))!.Value, 156.66m, 156.67m);
    }

    [Fact]
    public void A_gap_of_more_than_half_the_window_breaks_the_line()
    {
        var rows = new[]
        {
            Row(160m, From.AddDays(-2), From.AddDays(3)),
            Row(150m, From.AddDays(4), null),
        };

        var runs = HistoryAverage.Runs(rows, From, To, Day);

        Assert.Equal(2, runs.Count);
        Assert.Equal(From.AddDays(3).AddHours(12), runs[0][^1].Time);
        Assert.Equal(From.AddDays(4).AddHours(12), runs[1][0].Time);
        Assert.Equal(150m, runs[1][^1].PriceCents);
    }

    [Fact]
    public void A_gap_between_fractions_of_seconds_still_breaks_the_line()
    {
        // As the feed's times are: 5:10:00.234403.
        var rows = new[]
        {
            Row(160m, From.AddDays(-2).AddTicks(2_344_030), From.AddDays(3).AddTicks(1_234_567)),
            Row(150m, From.AddDays(4).AddTicks(8_765_432), null),
        };

        var runs = HistoryAverage.Runs(rows, From, To, Day);

        Assert.Equal(2, runs.Count);
        Assert.InRange(runs[0][^1].Time, From.AddDays(3).AddHours(12), From.AddDays(3).AddHours(12).AddSeconds(1));
        Assert.InRange(runs[1][0].Time, From.AddDays(4).AddHours(12), From.AddDays(4).AddHours(12).AddSeconds(2));
    }

    [Fact]
    public void Nothing_to_average_gives_no_line()
    {
        Assert.Empty(HistoryAverage.Runs([], From, To, Day));
        Assert.Empty(HistoryAverage.Runs([Row(160m, From.AddDays(-3), null)], To, From, Day));
        Assert.Empty(HistoryAverage.Runs([Row(160m, To.AddHours(-1), null)], From, To, Day));
    }

    [Fact]
    public void A_mean_counts_each_price_for_as_long_as_it_was_posted_and_only_while_priced()
    {
        var rows = new[]
        {
            Row(170m, From.AddDays(-5), From.AddDays(1)),
            Row(150m, From.AddDays(1), From.AddDays(4)),
            new PriceHistoryDto("Régulier", null, false, From.AddDays(4), From.AddDays(6)),
            Row(160m, From.AddDays(6), null),
        };

        var means = HistoryAverage.Means([new SeriesSource("1", "A", 0, rows)], "Régulier", From, To);

        // 1 day at 170, 3 at 150, 4 at 160; the 2 unavailable days don't count.
        Assert.Equal(TimeSpan.FromDays(8), means.Span);
        Assert.Equal(Math.Round((170m + 3 * 150m + 4 * 160m) / 8, 2), means.Cents["1"]);
    }

    [Fact]
    public void Compared_means_leave_out_the_time_one_station_had_no_price()
    {
        // B wasn't selling it while A was at 180: over the time both had a price, A was the cheaper.
        var means = HistoryAverage.Means(
            [
                new SeriesSource("A", "A", 0, [Row(180m, From.AddDays(-2), From.AddDays(2)), Row(150m, From.AddDays(2), null)]),
                new SeriesSource("B", "B", 1, [
                    new PriceHistoryDto("Régulier", null, false, From.AddDays(-2), From.AddDays(2)),
                    Row(151m, From.AddDays(2), null),
                ]),
            ],
            "Régulier",
            From,
            To);

        Assert.Equal(TimeSpan.FromDays(8), means.Span);
        Assert.Equal((150m, 151m), (means.Cents["A"], means.Cents["B"]));
    }

    [Fact]
    public void Stations_with_too_little_time_priced_together_have_no_means()
    {
        // Each priced 8 days of 10, but all three together only 4.
        var means = HistoryAverage.Means(
            [
                new SeriesSource("A", "A", 0, [Row(150m, From, From.AddDays(8))]),
                new SeriesSource("B", "B", 1, [Row(151m, From.AddDays(2), null)]),
                new SeriesSource("C", "C", 2, [Row(152m, From, From.AddDays(2)), Row(152m, From.AddDays(4), null)]),
            ],
            "Régulier",
            From,
            To);

        Assert.Empty(means.Cents);
    }

    [Fact]
    public void Compared_means_are_over_the_same_stretch_and_need_most_of_it_priced()
    {
        var means = HistoryAverage.Means(
            [
                new SeriesSource("1", "A", 0, [Row(170m, From.AddDays(-5), From.AddDays(5)), Row(150m, From.AddDays(5), null)]),
                new SeriesSource("2", "B", 1, [Row(158m, To.AddDays(-3), null)]),
                new SeriesSource("3", "C", 2, [Row(160m, From.AddDays(-5), From.AddDays(6)), Row(162m, From.AddDays(6), null)]),
                new SeriesSource("4", "D", 3, [new PriceHistoryDto("Diesel", 190m, true, From, null)]),
            ],
            "Régulier",
            From,
            To);

        Assert.Equal(TimeSpan.FromDays(10), means.Span);
        Assert.Equal(160m, means.Cents["1"]);
        Assert.Equal(160.8m, means.Cents["3"]);
        // Three days of ten: not the same stretch as the others'.
        Assert.False(means.Cents.ContainsKey("2"));
        Assert.False(means.Cents.ContainsKey("4"));
    }

    [Fact]
    public void Compared_means_start_with_the_first_price_when_the_history_is_shorter_than_the_period()
    {
        var means = HistoryAverage.Means(
            [
                new SeriesSource("1", "A", 0, [Row(160m, From.AddDays(4), null)]),
                new SeriesSource("2", "B", 1, [Row(150m, From.AddDays(4), From.AddDays(7)), Row(156m, From.AddDays(7), null)]),
            ],
            "Régulier",
            From,
            To);

        Assert.Equal(TimeSpan.FromDays(6), means.Span);
        Assert.Equal(160m, means.Cents["1"]);
        Assert.Equal(153m, means.Cents["2"]);
    }

    private static decimal BruteForce(List<PriceHistoryDto> rows, DateTimeOffset time, TimeSpan window)
    {
        decimal area = 0, seconds = 0;
        foreach (var row in rows)
        {
            var start = row.ValidFrom > time - window ? row.ValidFrom : time - window;
            var end = (row.ValidTo ?? time) < time ? row.ValidTo!.Value : time;
            if (end > start)
            {
                var length = (decimal)(end - start).TotalSeconds;
                area += length * row.PriceCents!.Value;
                seconds += length;
            }
        }

        return area / seconds;
    }

    private static PriceHistoryDto Row(decimal price, DateTimeOffset from, DateTimeOffset? to) => new("Régulier", price, true, from, to);
}
