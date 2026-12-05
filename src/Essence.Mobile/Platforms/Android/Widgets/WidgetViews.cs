using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.OS;
using SizeF = Android.Util.SizeF;
using Android.Views;
using Android.Widget;
using System.Runtime.Versioning;
using Essence.Mobile.Services;
using Essence.UI.App.Widgets;
using Color = Android.Graphics.Color;

namespace Essence.Mobile.Widgets;

/// <summary>
/// A widget's views (layout/widget_essence.xml) from what <see cref="WidgetFeeds"/> answered: its fixed rows when all the
/// stations fit whole in the widget's height; on Android 12+, a smaller widget lists them all, scrolling, in the rows' place
/// (before, it leaves out the last ones, the dearest favorites, rather than cut one).
/// </summary>
internal static class WidgetViews
{
    private const int Rows = 5;

    /// <summary>
    /// A station's row in widget_essence.xml: its two lines of text (14 and 12 sp, 35 dp together at the default font size)
    /// and 1 dp to spare. The rows share the height left (layout_weight), so the slack spreads between them rather than
    /// under the last. The text grows with the phone's font size.
    /// </summary>
    private static int RowDp(float fontScale) => (int)Math.Ceiling((35 * fontScale) + 1);

    /// <summary>
    /// Around the rows: the widget's 5 dp padding above and below, the header (18 dp of text at the default size) and 2 dp
    /// under it, and the footer: ↻ is 24 dp, and "Updated" outgrows it on two lines (11 sp, 15 dp each) when it has notes
    /// about the location, or at a large font size. Sized so a widget two cells high (104 dp on a Pixel) fits one station, three
    /// (164 dp) three, and a Samsung's (137 and 190 dp) two and three.
    /// </summary>
    private static int ChromeDp(float fontScale, int footerLines = 1) =>
        (int)Math.Ceiling(10 + (18 * fontScale) + 2 + Math.Max(24, 15 * fontScale * footerLines));

    /// <summary>
    /// Below this, layout/widget_compact.xml (the header and one station, no "Updated" line): a Pixel's one cell (104 dp) fits
    /// the full layout at the default text size, not at 130 %.
    /// </summary>
    private static int FullMinDp(float fontScale, int footerLines) => ChromeDp(fontScale, footerLines) + RowDp(fontScale);

    /// <summary>The narrowest the widgets get (widget_*_info.xml's minResizeWidth).</summary>
    private const int MinWidthDp = 180;

    /// <summary>layout/widget_row.xml, a station in the scrolling list.</summary>
    private static readonly (int Row, int Logo, int Monogram, int Name, int Detail, int Price) ListRowIds =
        (Resource.Id.row, Resource.Id.row_logo, Resource.Id.row_monogram, Resource.Id.row_name, Resource.Id.row_detail, Resource.Id.row_price);

    private static readonly (int Row, int Logo, int Monogram, int Name, int Detail, int Price)[] RowIds =
    [
        (Resource.Id.row0, Resource.Id.row0_logo, Resource.Id.row0_monogram, Resource.Id.row0_name, Resource.Id.row0_detail, Resource.Id.row0_price),
        (Resource.Id.row1, Resource.Id.row1_logo, Resource.Id.row1_monogram, Resource.Id.row1_name, Resource.Id.row1_detail, Resource.Id.row1_price),
        (Resource.Id.row2, Resource.Id.row2_logo, Resource.Id.row2_monogram, Resource.Id.row2_name, Resource.Id.row2_detail, Resource.Id.row2_price),
        (Resource.Id.row3, Resource.Id.row3_logo, Resource.Id.row3_monogram, Resource.Id.row3_name, Resource.Id.row3_detail, Resource.Id.row3_price),
        (Resource.Id.row4, Resource.Id.row4_logo, Resource.Id.row4_monogram, Resource.Id.row4_name, Resource.Id.row4_detail, Resource.Id.row4_price),
    ];

    /// <param name="locate">↻ finds where you are before refreshing (<see cref="WidgetLocationService"/>).</param>
    /// <param name="options">The widget's size as the launcher last gave it (AppWidgetManager.GetAppWidgetOptions).</param>
    public static RemoteViews Build(Context context, WidgetKind kind, WidgetView view, bool locate, Bundle? options)
    {
        var fontScale = context.Resources?.Configuration?.FontScale ?? 1f;
        var footerLines = FooterLines(view);

        // Android 12+: one layout per size, and the launcher shows the largest that fits, as the widget is resized: the
        // compact one whatever the height; from one row's height, the stations scrolling when they're more than one; and from
        // the height where all the rows fit whole, the fixed rows (more stations than rows scroll at any height).
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            var lines = view.Lines.Count;
            var sizes = new Dictionary<SizeF, RemoteViews> { [new SizeF(MinWidthDp, 1)] = Compact(context, kind, view, locate) };
            if (lines > 1)
            {
                sizes[new SizeF(MinWidthDp, HeightFor(1, fontScale, footerLines))] = Scrolling(context, kind, view, locate);
            }

            if (lines <= Rows)
            {
                sizes[new SizeF(MinWidthDp, HeightFor(Math.Max(1, lines), fontScale, footerLines))] = Build(context, kind, view, locate, Rows);
            }

            return new RemoteViews(sizes);
        }

        // Before, the height the launcher gave, built again when it changes (EssenceWidget.OnAppWidgetOptionsChanged).
        var height = options?.GetInt(AppWidgetManager.OptionAppwidgetMaxHeight) ?? 0;
        return height > 0 && height < FullMinDp(fontScale, footerLines)
            ? Compact(context, kind, view, locate)
            : Build(context, kind, view, locate, RowsThatFit(height, view.Lines.Count, fontScale, footerLines));
    }

    /// <summary>
    /// layout/widget_compact.xml, for a widget too short for the full layout: the header with ↻ in it, and the first station
    /// (the cheapest favorite) or the message; no "Updated" line.
    /// </summary>
    private static RemoteViews Compact(Context context, WidgetKind kind, WidgetView view, bool locate)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_compact);
        views.SetTextViewText(Resource.Id.title, view.Title);
        views.SetTextViewText(Resource.Id.fuel, view.Fuel);
        views.SetOnClickPendingIntent(Resource.Id.widget_root, Open(context, view.Tap));
        views.SetOnClickPendingIntent(Resource.Id.refresh, locate ? Locate(context, kind) : Refresh(context, kind));
        if (view.Lines.Count > 0)
        {
            SetRow(views, RowIds[0], view.Lines[0]);
            views.SetOnClickPendingIntent(RowIds[0].Row, Open(context, view.Lines[0].Tap));
        }

        views.SetViewVisibility(Resource.Id.message, view.Message is null ? ViewStates.Gone : ViewStates.Visible);
        views.SetTextViewText(Resource.Id.message, view.Message ?? "");
        return views;
    }

    /// <summary>
    /// The fixed layout with a list in place of its rows: every station, scrolling, each row opening its own (a fill-in for
    /// <see cref="OpenTemplate"/>: a list's rows can't each have their own pending intent).
    /// </summary>
    [SupportedOSPlatform("android31.0")]
    private static RemoteViews Scrolling(Context context, WidgetKind kind, WidgetView view, bool locate)
    {
        var views = Build(context, kind, view, locate, rows: 0);
        views.SetViewVisibility(Resource.Id.rows, ViewStates.Gone);
        views.SetViewVisibility(Resource.Id.list, ViewStates.Visible);
        var items = new RemoteViews.RemoteCollectionItems.Builder().SetHasStableIds(true).SetViewTypeCount(1);
        foreach (var line in view.Lines)
        {
            var item = new RemoteViews(context.PackageName, Resource.Layout.widget_row);
            SetRow(item, ListRowIds, line);
            item.SetOnClickFillInIntent(Resource.Id.row, new Intent().SetData(Link(line.Tap)));
            items.AddItem(line.StationId, item);
        }

        views.SetRemoteAdapter(Resource.Id.list, items.Build());
        views.SetPendingIntentTemplate(Resource.Id.list, OpenTemplate(context, kind));
        return views;
    }

    private static void SetRow(RemoteViews views, (int Row, int Logo, int Monogram, int Name, int Detail, int Price) ids, WidgetLine line)
    {
        views.SetViewVisibility(ids.Row, ViewStates.Visible);
        views.SetInt(ids.Logo, "setColorFilter", Color.ParseColor(line.Brand.Background).ToArgb());
        views.SetTextViewText(ids.Monogram, line.Brand.Monogram);
        views.SetTextColor(ids.Monogram, Color.ParseColor(line.Brand.Foreground));
        views.SetTextViewText(ids.Name, line.Name);
        views.SetTextViewText(ids.Detail, line.Detail);
        views.SetTextViewText(ids.Price, line.Price);
        views.SetContentDescription(ids.Row, $"{line.Name}, {line.Price}, {line.Detail}");
    }

    /// <summary>How many rows fit whole in <paramref name="heightDp"/>: at least one, all of them when the height isn't known.</summary>
    public static int RowsThatFit(int heightDp, int lines, float fontScale = 1f, int footerLines = 1) =>
        heightDp <= 0 ? lines : Math.Clamp((heightDp - ChromeDp(fontScale, footerLines)) / RowDp(fontScale), 1, lines);

    private static int HeightFor(int rows, float fontScale, int footerLines) =>
        ChromeDp(fontScale, footerLines) + (rows * RowDp(fontScale));

    /// <summary>"Updated 8:10 a.m." fits one line; with notes about the location ("· located at 7:55 · approximate"), two.</summary>
    private static int FooterLines(WidgetView view) => view.Updated.Contains(" · ", StringComparison.Ordinal) ? 2 : 1;

    private static RemoteViews Build(Context context, WidgetKind kind, WidgetView view, bool locate, int rows)
    {
        var views = new RemoteViews(context.PackageName, Resource.Layout.widget_essence);
        views.SetTextViewText(Resource.Id.title, view.Title);
        views.SetTextViewText(Resource.Id.fuel, view.Fuel);
        views.SetTextViewText(Resource.Id.updated, view.Updated);
        views.SetOnClickPendingIntent(Resource.Id.widget_root, Open(context, view.Tap));
        views.SetOnClickPendingIntent(Resource.Id.refresh, locate ? Locate(context, kind) : Refresh(context, kind));

        // Said even though they're the layout's own: as a widget is resized, the launcher applies these views to the ones the
        // scrolling list's left (same layout), and the list would stay over the rows.
        views.SetViewVisibility(Resource.Id.rows, ViewStates.Visible);
        views.SetViewVisibility(Resource.Id.list, ViewStates.Gone);

        for (var i = 0; i < Rows; i++)
        {
            var ids = RowIds[i];
            if (i >= view.Lines.Count || i >= rows)
            {
                views.SetViewVisibility(ids.Row, ViewStates.Gone);
                continue;
            }

            SetRow(views, ids, view.Lines[i]);
            views.SetOnClickPendingIntent(ids.Row, Open(context, view.Lines[i].Tap));
        }

        views.SetViewVisibility(Resource.Id.message, view.Message is null ? ViewStates.Gone : ViewStates.Visible);
        views.SetTextViewText(Resource.Id.message, view.Message ?? "");
        return views;
    }

    /// <summary>
    /// Opens the app on a path of the map page (DeepLinks). Each path is its own intent (by its data), so the rows keep their
    /// own taps. Another app could open the same paths, MainActivity being the launcher's: they only show a station or a list,
    /// or start a trip to a saved place, and DeepLinks accepts nothing else.
    /// </summary>
    private static PendingIntent Open(Context context, string tap)
    {
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction(Intent.ActionView)!
            .SetData(Link(tap))!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop)!;
        return PendingIntent.GetActivity(context, 0, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }

    /// <summary>
    /// <see cref="Open"/> for the scrolling list's rows, which fill in their link. Mutable, as a fill-in needs, but it can
    /// only open MainActivity, whose DeepLinks accept nothing else than their paths.
    /// </summary>
    [SupportedOSPlatform("android31.0")]
    private static PendingIntent OpenTemplate(Context context, WidgetKind kind)
    {
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction(Intent.ActionView)!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop)!;
        return PendingIntent.GetActivity(context, 100 + (int)kind, intent, PendingIntentFlags.Mutable | PendingIntentFlags.UpdateCurrent)!;
    }

    private static Android.Net.Uri Link(string tap) => Android.Net.Uri.Parse($"{DeepLinks.Scheme}://{DeepLinks.Host}{tap}")!;

    /// <summary>
    /// Starts the location service itself, not through a broadcast: Android lets a foreground service use the location when a
    /// tap on a widget starts it, an exemption a hop through the app may lose.
    /// </summary>
    private static PendingIntent Locate(Context context, WidgetKind kind) => PendingIntent.GetForegroundService(
        context, (int)kind, new Intent(context, typeof(WidgetLocationService)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    private static PendingIntent Refresh(Context context, WidgetKind kind)
    {
        var intent = new Intent().SetComponent(EssenceWidget.ComponentFor(context, kind))!.SetAction(EssenceWidget.RefreshAction)!;
        return PendingIntent.GetBroadcast(context, (int)kind, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }
}
