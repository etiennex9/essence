using Android.App;
using Android.Appwidget;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.Core.App;
using Essence.Mobile.Services;
using Essence.UI.App.Widgets;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;

namespace Essence.Mobile.Widgets;

/// <summary>
/// A widget's settings, when it's added (Android 12 and later skip it: the defaults apply, and touching and holding the widget
/// reopens it): where Best near a place ranks from, or a frequent route's two places, and from where you are, where it goes
/// instead once you're there (to Home, and to Work once home). The favorites widget has none. The widget's title shows at the
/// top as it will on the home screen. With Where I am chosen, a note says how up to date that is, offers to keep it so
/// (<see cref="WidgetLocationActivity"/>), and the location is asked for when the app has never had it.
/// </summary>
[Activity(
    Name = "io.github.etiennex9.essence.widgets.WidgetConfigActivity",
    Exported = true,
    Label = "@string/widget_config_title",
    Theme = "@style/Maui.MainTheme.NoActionBar")]
[IntentFilter([AppWidgetManager.ActionAppwidgetConfigure])]
public sealed class WidgetConfigActivity : AppCompatActivity
{
    private const int AskLocation = 1;

    /// <summary>The choices on the screen, kept while Android makes it again (turned, dark mode, the process gone).</summary>
    private const string ChoicesKey = "choices";

    private int _widgetId = AppWidgetManager.InvalidAppwidgetId;
    private WidgetKind _kind;
    private IStringLocalizer<Strings> _l = null!;
    private IPreferenceStore _preferences = null!;
    private SavedPlaces _places = null!;
    private SettingsScreen _screen = null!;
    private Preview? _preview;

    /// <summary>Best near a place: where it ranks from. A route: where it starts.</summary>
    private ChoiceCard<WidgetPlaceRef?>? _from;

    /// <summary>A route: where it goes.</summary>
    private ChoiceCard<WidgetPlaceRef?>? _to;

    /// <summary>A route from where you are: where it goes once there; null to say you're there.</summary>
    private ChoiceCard<WidgetPlaceRef?>? _otherwise;

    private TextView? _otherwiseCaption;
    private Note? _youNote;
    private TextView? _problem;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _widgetId = Intent?.Extras?.GetInt(AppWidgetManager.ExtraAppwidgetId, AppWidgetManager.InvalidAppwidgetId) ?? AppWidgetManager.InvalidAppwidgetId;
        // Leaving without Done doesn't add the widget (before Android 12).
        SetResult(Result.Canceled, ResultIntent());
        var kind = EssenceWidget.KindOf(AppWidgetManager.GetInstance(this)?.GetAppWidgetInfo(_widgetId)?.Provider?.ClassName);
        if (_widgetId == AppWidgetManager.InvalidAppwidgetId || kind is null or WidgetKind.Favorites)
        {
            Finish();
            return;
        }

        _kind = kind.Value;
        AppCulture.Apply(this);
        var services = IPlatformApplication.Current!.Services;
        _l = services.GetRequiredService<IStringLocalizer<Strings>>();
        _preferences = services.GetRequiredService<IPreferenceStore>();
        _places = new SavedPlaces(_preferences);
        _places.LoadAsync().GetAwaiter().GetResult();
        var config = savedInstanceState?.GetString(ChoicesKey) is { } kept
            ? WidgetConfigs.FromJson(kept)
            : WidgetConfigs.ReadAsync(_preferences, _widgetId).AsTask().GetAwaiter().GetResult();
        var fuel = Fuels.Normalize(_preferences.GetAsync(Fuels.PreferenceKey).AsTask().GetAwaiter().GetResult());

        _screen = new SettingsScreen(this);
        var trip = _kind == WidgetKind.Trip;
        _screen.Title(trip ? _l["BestOnTheWay"] : _l["BestNearYou"], trip ? _l["WidgetTripIntro"] : _l["WidgetBestIntro"]);
        var you = new ChoiceItem<WidgetPlaceRef?>(_l["WidgetYouOption"], Resource.Drawable.settings_icon_you, WidgetPlaceRef.You);
        var saved = _places.Places.Select(p => new ChoiceItem<WidgetPlaceRef?>(PlaceName(p), IconOf(p.Kind), WidgetPlaceRef.For(p))).ToList();
        if (!trip)
        {
            _preview = _screen.Preview(fuel);
            _screen.Caption(_l["WidgetRankFrom"]);
            _from = _screen.Choices([you, .. saved], (config.Origin ?? WidgetRefresher.DefaultOrigin).Current(_places));
            AddYouNote();
        }
        else if (saved.Count == 0)
        {
            var none = _screen.Note(Resource.Drawable.settings_icon_place);
            none.Text.Text = _l["WidgetNoPlacesYet"];
            _screen.Content.AddView(none.Box);
            _screen.Done(_l["WidgetOpenPlaces"], OpenPlaces);
            _screen.Show();
            return;
        }
        else
        {
            var (from, to) = WidgetRefresher.DefaultRoute(config, _places);
            _preview = _screen.Preview(fuel);
            _screen.Caption(_l["WidgetFrom"]);
            _from = _screen.Choices([you, .. saved], from?.Current(_places) ?? saved[0].Value);
            AddYouNote();
            _screen.Caption(_l["WidgetTo"]);
            _to = _screen.Choices(saved, to?.Current(_places) ?? saved[^1].Value);
            _otherwiseCaption = _screen.Caption(_l["WidgetWhenThere"]);
            var stay = new ChoiceItem<WidgetPlaceRef?>(_l["WidgetWhenThereSay"], Resource.Drawable.settings_icon_there, null);
            _otherwise = _screen.Choices([stay, .. saved], config.Otherwise?.Current(_places));
        }

        _problem = _screen.Problem();
        _screen.Done(_l["WidgetAdd"], Save);
        foreach (var card in Cards())
        {
            card.Changed += Update;
        }

        Update();
        _screen.Show();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        if (_from is not null)
        {
            // The place to go once there as chosen, even while it isn't offered: choosing Where I am again shows it.
            outState.PutString(ChoicesKey, WidgetConfigs.ToJson(Chosen(_otherwise?.Selected)));
        }
    }

    /// <summary>Back from turning Follow on, or from Android's settings: the note says what's true now.</summary>
    protected override void OnResume()
    {
        base.OnResume();
        UpdateYouNote();
    }

    private IEnumerable<ChoiceCard<WidgetPlaceRef?>> Cards() => new[] { _from, _to, _otherwise }.OfType<ChoiceCard<WidgetPlaceRef?>>();

    /// <summary>Under where it ranks from or starts, while that's Where I am: how up to date it is, and the way to keep it so.</summary>
    private void AddYouNote()
    {
        _youNote = _screen.Note(Resource.Drawable.settings_icon_info);
        _youNote.Action.Text = _l["WidgetKeepUpToDate"];
        _youNote.Action.Click += (_, _) => StartActivity(new Intent(this, typeof(WidgetLocationActivity)));
        _screen.Content.AddView(_youNote.Box);
    }

    /// <summary>
    /// After a choice: the place to go once there is offered only from where you are, and never the place it goes to; the
    /// widget's title says what it will show; the note and the problem follow.
    /// </summary>
    private void Update()
    {
        var from = _from?.Selected;
        if (_otherwise is not null && _otherwiseCaption is not null)
        {
            var fromYou = from?.IsYou == true;
            _otherwise.Visible = fromYou;
            _otherwiseCaption.Visibility = fromYou ? ViewStates.Visible : ViewStates.Gone;
            var to = _to?.Selected;
            _otherwise.Hide(place => place is not null && place == to, instead: null);
        }

        if (_preview is not null && from is not null)
        {
            _preview.Show(WidgetTitle(from, _to?.Selected), Otherwise() is { } other && _to is not null
                ? _l["WidgetOnceThere", _l["WidgetRoute", NameOf(from), NameOf(other)]].Value
                : null);
        }

        if (_problem is not null)
        {
            _problem.Visibility = ViewStates.Gone;
        }

        UpdateYouNote();
    }

    /// <summary>The widget's title on the home screen, as WidgetFeeds writes it.</summary>
    private string WidgetTitle(WidgetPlaceRef from, WidgetPlaceRef? to) => _kind == WidgetKind.BestNear || to is null
        ? _l["WidgetBestNear", NameOf(from)]
        : _l["WidgetRoute", NameOf(from), NameOf(to)];

    private string NameOf(WidgetPlaceRef place) => place.NameIn(_places, _l);

    /// <summary>The place to go once there, when it's offered and one is chosen.</summary>
    private WidgetPlaceRef? Otherwise() => _otherwise is { Visible: true } ? _otherwise.Selected : null;

    private void UpdateYouNote()
    {
        if (_youNote is null)
        {
            return;
        }

        _youNote.Box.Visibility = _from?.Selected?.IsYou == true ? ViewStates.Visible : ViewStates.Gone;
        var access = WidgetLocator.Access(this);
        _youNote.Text.Text = access switch
        {
            WidgetLocationAccess.AllTheTime => _l["WidgetYouKept"],
            WidgetLocationAccess.NotAllowed => _l["WidgetYouWillAsk"],
            _ when WidgetLocator.IsFollowOn() => _l["WidgetYouPaused"],
            _ => _l["WidgetYouOnTap"],
        };
        _youNote.Action.Visibility = BuildInfo.Current.BackgroundLocation && access != WidgetLocationAccess.AllTheTime
            ? ViewStates.Visible
            : ViewStates.Gone;
    }

    /// <summary>
    /// Saves the choices; with Where I am chosen and no location allowed yet, asks for it first (and saves whatever the
    /// answer: the widget then says to allow it).
    /// </summary>
    private void Save()
    {
        if (_kind == WidgetKind.Trip && _from?.Selected == _to?.Selected)
        {
            _problem!.Text = _l["WidgetSamePlace"];
            _problem.Visibility = ViewStates.Visible;
            return;
        }

        if (_from?.Selected?.IsYou == true && !WidgetLocator.HasLocation(this))
        {
            ActivityCompat.RequestPermissions(
                this, [Android.Manifest.Permission.AccessCoarseLocation, Android.Manifest.Permission.AccessFineLocation], AskLocation);
            return;
        }

        SaveAndClose();
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == AskLocation)
        {
            SaveAndClose();
        }
    }

    private void SaveAndClose()
    {
        WidgetConfigs.WriteAsync(_preferences, _widgetId, Chosen(Otherwise())).AsTask().GetAwaiter().GetResult();
        SetResult(Result.Ok, ResultIntent());
        WidgetUpdates.Schedule(this);
        WidgetUpdates.RefreshNow(this);
        Finish();
    }

    private WidgetConfig Chosen(WidgetPlaceRef? otherwise) => _kind == WidgetKind.BestNear
        ? new WidgetConfig(Origin: _from?.Selected)
        : new WidgetConfig(From: _from?.Selected, To: _to?.Selected, Otherwise: otherwise);

    private void OpenPlaces()
    {
        var intent = new Intent(this, typeof(MainActivity))
            .SetAction(Intent.ActionView)!
            .SetData(Android.Net.Uri.Parse($"{DeepLinks.Scheme}://{DeepLinks.Host}/?view=places"))!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
        StartActivity(intent);
        Finish();
    }

    /// <summary>How a saved place is offered: Home, Work, its name, or its address.</summary>
    private string PlaceName(SavedPlace place) => place.Kind switch
    {
        PlaceKind.Home => _l["Home"],
        PlaceKind.Work => _l["Work"],
        _ => string.IsNullOrEmpty(place.Name) ? place.Address ?? _l["WidgetPlace"] : place.Name,
    };

    /// <summary>The app's icons for the places: a house, a briefcase, a pin.</summary>
    private static int IconOf(PlaceKind kind) => kind switch
    {
        PlaceKind.Home => Resource.Drawable.settings_icon_home,
        PlaceKind.Work => Resource.Drawable.settings_icon_work,
        _ => Resource.Drawable.settings_icon_place,
    };

    private Intent ResultIntent() => new Intent().PutExtra(AppWidgetManager.ExtraAppwidgetId, _widgetId)!;
}
