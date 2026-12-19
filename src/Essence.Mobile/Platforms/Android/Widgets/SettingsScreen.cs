using Android.App;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using AndroidX.Core.View;
using Button = Android.Widget.Button;
using Color = Android.Graphics.Color;
using Orientation = Android.Widget.Orientation;
using RadioButton = Android.Widget.RadioButton;
using ScrollView = Android.Widget.ScrollView;
using Typeface = Android.Graphics.Typeface;
using TypefaceStyle = Android.Graphics.TypefaceStyle;
using View = Android.Views.View;

namespace Essence.Mobile.Widgets;

/// <summary>
/// How the widgets' own screens look (their settings, Follow where I am): the app's colors (essence.css's, light or dark as the
/// app is set to be), a title, captioned cards of choices with their icons, notes, and the main button kept at the bottom.
/// Built in code: the choices depend on the saved places. The screen goes under the system bars, with its own background
/// there and icons that show on it.
/// </summary>
internal sealed class SettingsScreen
{
    private const int MatchParent = ViewGroup.LayoutParams.MatchParent;
    private const int WrapContent = ViewGroup.LayoutParams.WrapContent;

    private readonly Activity _activity;
    private readonly LinearLayout _root;

    public SettingsScreen(Activity activity)
    {
        _activity = activity;
        Content = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        Content.SetPadding(Dp(20), Dp(32), Dp(20), Dp(24));
        var scroll = new ScrollView(activity) { FillViewport = true };
        scroll.AddView(Content);
        Bottom = new LinearLayout(activity) { Orientation = Orientation.Vertical, Visibility = ViewStates.Gone };
        Bottom.SetPadding(Dp(20), Dp(12), Dp(20), Dp(16));
        _root = new LinearLayout(activity) { Orientation = Orientation.Vertical };
        _root.SetBackgroundColor(new Color(Bg));
        _root.AddView(scroll, new LinearLayout.LayoutParams(MatchParent, 0, 1));
        _root.AddView(Bottom, new LinearLayout.LayoutParams(MatchParent, WrapContent));
        // Clear of the system bars: the root, which has no padding of its own, takes their insets as its padding.
        _root.SetFitsSystemWindows(true);
    }

    /// <summary>What scrolls: the title, the choices and the notes.</summary>
    public LinearLayout Content { get; }

    /// <summary>Below it, always in sight: the main button.</summary>
    public LinearLayout Bottom { get; }

    public int Bg => ColorOf(Resource.Color.settings_bg);

    public int Surface => ColorOf(Resource.Color.settings_surface);

    public int TextColor => ColorOf(Resource.Color.settings_text);

    public int Muted => ColorOf(Resource.Color.settings_muted);

    public int Accent => ColorOf(Resource.Color.settings_accent);

    /// <summary>Shows the screen, under the system bars, with their icons dark over the light theme and light over the dark.</summary>
    public void Show()
    {
        if (_activity.Window is { } window)
        {
            WindowCompat.SetDecorFitsSystemWindows(window, false);
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                // Android 15 and later draw the screen under them already, and ignore their colors.
                window.SetStatusBarColor(Color.Transparent);
                window.SetNavigationBarColor(Color.Transparent);
            }

            if (WindowCompat.GetInsetsController(window, window.DecorView) is { } bars)
            {
                var night = (_activity.Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes;
                bars.AppearanceLightStatusBars = !night;
                bars.AppearanceLightNavigationBars = !night;
            }
        }

        _activity.SetContentView(_root);
    }

    /// <summary>The screen's title, and what it's for under it.</summary>
    public void Title(string title, string? intro = null)
    {
        var heading = Text(title, 26, TextColor, bold: true);
        ViewCompat.SetAccessibilityHeading(heading, true);
        Content.AddView(heading);
        if (intro is not null)
        {
            var line = Text(intro, 15, Muted);
            line.SetPadding(0, Dp(6), 0, 0);
            Content.AddView(line);
        }
    }

    /// <summary>The caption over a card of choices.</summary>
    public TextView Caption(string text)
    {
        var caption = Text(text, 14, Muted, medium: true);
        caption.SetPadding(Dp(4), Dp(24), Dp(4), Dp(8));
        ViewCompat.SetAccessibilityHeading(caption, true);
        Content.AddView(caption);
        return caption;
    }

    /// <summary>A paragraph of the screen's text.</summary>
    public TextView Paragraph(string text, float size = 15, bool bold = false, ViewGroup? into = null)
    {
        var paragraph = Text(text, size, TextColor, bold);
        paragraph.SetLineSpacing(0, 1.15f);
        paragraph.SetPadding(0, Dp(14), 0, 0);
        (into ?? Content).AddView(paragraph);
        return paragraph;
    }

    /// <summary>
    /// A card of choices, one taken: each a row with its icon, its name and a dot, the one taken tinted. A radio group, so
    /// that TalkBack says which is taken, and of how many.
    /// </summary>
    public ChoiceCard<T> Choices<T>(IEnumerable<ChoiceItem<T>> items, T selected)
    {
        // Android doesn't restore the choices by id: generated ids differ once the screen is made again, and after the
        // process is gone may land on views of another kind. The screens keep the choices themselves.
        var group = new RadioGroup(_activity) { Id = View.GenerateViewId(), Orientation = Orientation.Vertical, SaveEnabled = false };
        group.Background = CardBackground();
        group.ClipToOutline = true;
        group.ShowDividers = ShowDividers.Middle;
        var line = new GradientDrawable();
        line.SetColor(ColorOf(Resource.Color.settings_border));
        line.SetSize(0, Math.Max(1, Dp(1) / 2));
        // From the names, past the icons.
        group.SetDividerDrawable(new InsetDrawable(line, Dp(56), 0, 0, 0));
        var card = new ChoiceCard<T>(group);
        int? first = null, chosen = null;
        foreach (var item in items)
        {
            var row = ChoiceRow(item.Label, item.Icon);
            group.AddView(row, new RadioGroup.LayoutParams(MatchParent, WrapContent));
            card.Add(row, item.Value);
            first ??= row.Id;
            if (Equals(item.Value, selected))
            {
                chosen ??= row.Id;
            }
        }

        // The choice set up, else the first.
        if ((chosen ?? first) is { } check)
        {
            group.Check(check);
        }

        Content.AddView(group, new LinearLayout.LayoutParams(MatchParent, WrapContent));
        return card;
    }

    /// <summary>A tinted box with an icon: what's true now, and a way to change it.</summary>
    public Note Note(int icon)
    {
        var box = new LinearLayout(_activity) { Orientation = Orientation.Horizontal };
        box.SetPadding(Dp(16), Dp(14), Dp(16), Dp(10));
        box.Background = Rounded(ColorOf(Resource.Color.settings_note), Dp(12));
        var image = new ImageView(_activity) { ImportantForAccessibility = ImportantForAccessibility.No };
        image.SetImageResource(icon);
        image.ImageTintList = ColorStateList.ValueOf(new Color(Accent));
        box.AddView(image, new LinearLayout.LayoutParams(Dp(20), Dp(20)) { TopMargin = Dp(1), MarginEnd = Dp(12) });
        var column = new LinearLayout(_activity) { Orientation = Orientation.Vertical };
        var text = Text("", 14, TextColor);
        text.SetLineSpacing(0, 1.15f);
        text.SetPadding(0, 0, 0, Dp(4));
        column.AddView(text);
        var action = TextButton("", () => { });
        action.Visibility = ViewStates.Gone;
        // Its words line up with the note's; the ripple goes past them.
        action.TranslationX = -Dp(12);
        column.AddView(action, new LinearLayout.LayoutParams(WrapContent, WrapContent) { Gravity = GravityFlags.Start });
        box.AddView(column, new LinearLayout.LayoutParams(0, WrapContent, 1));
        var layout = new LinearLayout.LayoutParams(MatchParent, WrapContent) { TopMargin = Dp(12) };
        box.LayoutParameters = layout;
        return new Note(box, text, action);
    }

    /// <summary>
    /// What the widget will say at its top, as on the home screen: its title, the fuel, and a line under them when there's
    /// more to say (where it goes once there).
    /// </summary>
    public Preview Preview(string fuel)
    {
        var card = new LinearLayout(_activity) { Orientation = Orientation.Vertical, Focusable = true };
        card.SetPadding(Dp(16), Dp(14), Dp(16), Dp(14));
        card.Background = CardBackground(radius: 20);
        var header = new LinearLayout(_activity) { Orientation = Orientation.Horizontal };
        header.SetGravity(GravityFlags.CenterVertical);
        var title = Text("", 16, TextColor, bold: true);
        title.SetMaxLines(1);
        title.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        header.AddView(title, new LinearLayout.LayoutParams(0, WrapContent, 1));
        var chip = Text(fuel, 12, Accent);
        chip.SetPadding(Dp(8), Dp(2), Dp(8), Dp(2));
        chip.Background = Rounded(ColorOf(Resource.Color.settings_selected), Dp(999));
        header.AddView(chip, new LinearLayout.LayoutParams(WrapContent, WrapContent) { MarginStart = Dp(8) });
        card.AddView(header);
        var more = Text("", 14, Muted);
        more.SetPadding(0, Dp(4), 0, 0);
        more.Visibility = ViewStates.Gone;
        card.AddView(more);
        Content.AddView(card, new LinearLayout.LayoutParams(MatchParent, WrapContent) { TopMargin = Dp(20) });
        return new Preview(card, title, more, fuel);
    }

    /// <summary>
    /// What's wrong with the choices, hidden until there's something: above the main button, so that it shows where the
    /// button was pressed, however far the choices are scrolled.
    /// </summary>
    public TextView Problem()
    {
        var problem = Text("", 15, ColorOf(Resource.Color.settings_warning_text));
        problem.SetPadding(Dp(16), Dp(12), Dp(16), Dp(12));
        problem.Background = Rounded(ColorOf(Resource.Color.settings_warning_bg), Dp(12));
        problem.Visibility = ViewStates.Gone;
        problem.AccessibilityLiveRegion = AccessibilityLiveRegion.Polite;
        Bottom.AddView(problem, new LinearLayout.LayoutParams(MatchParent, WrapContent) { BottomMargin = Dp(12) });
        return problem;
    }

    /// <summary>The screen's main action, kept at the bottom.</summary>
    public Button Done(string text, Action onClick)
    {
        var button = PrimaryButton(text, onClick);
        Bottom.AddView(button, new LinearLayout.LayoutParams(MatchParent, WrapContent));
        Bottom.Visibility = ViewStates.Visible;
        return button;
    }

    /// <summary>A filled button: the action the screen is for.</summary>
    public Button PrimaryButton(string text, Action onClick)
    {
        var button = BaseButton(text, onClick, ColorOf(Resource.Color.settings_on_accent));
        button.Background = new RippleDrawable(Ripple(), Rounded(Accent, Dp(999)), null);
        return button;
    }

    /// <summary>An outlined button: another way.</summary>
    public Button SecondaryButton(string text, Action onClick)
    {
        var button = BaseButton(text, onClick, Accent);
        var outline = Rounded(Color.Transparent.ToArgb(), Dp(999));
        outline.SetStroke(Dp(1), new Color(ColorOf(Resource.Color.settings_border)));
        button.Background = new RippleDrawable(Ripple(), outline, Rounded(Color.Black.ToArgb(), Dp(999)));
        return button;
    }

    /// <summary>A button that's only its words: a small step aside.</summary>
    public Button TextButton(string text, Action onClick)
    {
        var button = BaseButton(text, onClick, Accent);
        button.SetPadding(Dp(12), 0, Dp(12), 0);
        // Android's smallest touch target.
        button.SetMinHeight(Dp(48));
        button.SetMinimumHeight(Dp(48));
        button.Background = new RippleDrawable(Ripple(), null, Rounded(Color.Black.ToArgb(), Dp(999)));
        return button;
    }

    /// <summary>A button in the scrolling content, under what's above it.</summary>
    public Button AddButton(Button button, ViewGroup? into = null)
    {
        (into ?? Content).AddView(button, new LinearLayout.LayoutParams(MatchParent, WrapContent) { TopMargin = Dp(12) });
        return button;
    }

    public int Dp(int dp) => (int)Math.Round(dp * (_activity.Resources?.DisplayMetrics?.Density ?? 1));

    private RadioButton ChoiceRow(string label, int icon)
    {
        var row = new RadioButton(_activity) { Id = View.GenerateViewId(), Text = label, TextSize = 16, SaveEnabled = false };
        row.SetTextColor(new Color(TextColor));
        row.SetButtonDrawable((Drawable?)null);
        row.SetCompoundDrawablesRelativeWithIntrinsicBounds(icon, 0, Resource.Drawable.settings_radio, 0);
        row.CompoundDrawablePadding = Dp(16);
        // The icon and the dot: the app's accent on the one taken.
        row.CompoundDrawableTintList = new ColorStateList(
            [[Android.Resource.Attribute.StateChecked], []], [Accent, Muted]);
        row.SetMinHeight(Dp(56));
        row.SetMinimumHeight(Dp(56));
        row.SetPadding(Dp(16), Dp(10), Dp(16), Dp(10));
        row.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
        var taken = new StateListDrawable();
        taken.AddState([Android.Resource.Attribute.StateChecked], new ColorDrawable(new Color(ColorOf(Resource.Color.settings_selected))));
        taken.AddState([], new ColorDrawable(Color.Transparent));
        row.Background = new RippleDrawable(Ripple(), taken, new ColorDrawable(Color.Black));
        return row;
    }

    private Button BaseButton(string text, Action onClick, int color)
    {
        var button = new Button(_activity) { Text = text, TextSize = 16 };
        button.SetAllCaps(false);
        button.SetTextColor(new Color(color));
        button.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        button.StateListAnimator = null;
        button.Elevation = 0;
        // 52dp tall, and taller when its words wrap in large text.
        button.SetPadding(Dp(20), Dp(12), Dp(20), Dp(12));
        button.SetMinHeight(Dp(52));
        button.SetMinimumHeight(Dp(52));
        button.Click += (_, _) => onClick();
        return button;
    }

    private TextView Text(string text, float size, int color, bool bold = false, bool medium = false)
    {
        var view = new TextView(_activity) { Text = text, TextSize = size };
        view.SetTextColor(new Color(color));
        if (bold)
        {
            view.SetTypeface(view.Typeface, TypefaceStyle.Bold);
        }
        else if (medium)
        {
            view.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
        }

        return view;
    }

    private GradientDrawable CardBackground(int radius = 12)
    {
        var card = Rounded(Surface, Dp(radius));
        card.SetStroke(Math.Max(1, Dp(1) / 2), new Color(ColorOf(Resource.Color.settings_border)));
        return card;
    }

    private static GradientDrawable Rounded(int color, int radius)
    {
        var shape = new GradientDrawable();
        shape.SetColor(color);
        shape.SetCornerRadius(radius);
        return shape;
    }

    private ColorStateList Ripple() => ColorStateList.ValueOf(new Color(ColorOf(Resource.Color.settings_ripple)));

    private int ColorOf(int id) => ContextCompat.GetColor(_activity, id);
}

/// <summary>A choice in a <see cref="ChoiceCard{T}"/>: its name, its icon, and what it stands for.</summary>
internal sealed record ChoiceItem<T>(string Label, int Icon, T Value);

/// <summary>A card of choices (<see cref="SettingsScreen.Choices"/>): the one taken, and when it changes.</summary>
internal sealed class ChoiceCard<T>(RadioGroup group)
{
    private readonly Dictionary<int, (RadioButton Row, T Value)> _rows = [];

    public RadioGroup Group { get; } = group;

    public T? Selected => _rows.TryGetValue(Group.CheckedRadioButtonId, out var row) ? row.Value : default;

    public event Action? Changed
    {
        add => Group.CheckedChange += (_, _) => value?.Invoke();
        remove => throw new NotSupportedException();
    }

    public bool Visible
    {
        get => Group.Visibility == ViewStates.Visible;
        set => Group.Visibility = value ? ViewStates.Visible : ViewStates.Gone;
    }

    public void Add(RadioButton row, T value) => _rows[row.Id] = (row, value);

    /// <summary>Hides the choices that <paramref name="hidden"/> picks; one taken gives way to <paramref name="instead"/>.</summary>
    public void Hide(Func<T, bool> hidden, T instead)
    {
        foreach (var (row, value) in _rows.Values)
        {
            row.Visibility = hidden(value) ? ViewStates.Gone : ViewStates.Visible;
        }

        if (_rows.TryGetValue(Group.CheckedRadioButtonId, out var taken) && taken.Row.Visibility == ViewStates.Gone)
        {
            Select(instead);
        }
    }

    public void Select(T value)
    {
        foreach (var (id, row) in _rows)
        {
            if (Equals(row.Value, value))
            {
                Group.Check(id);
                return;
            }
        }
    }
}

/// <summary>A note (<see cref="SettingsScreen.Note"/>): its box, its words, and the button under them.</summary>
internal sealed record Note(LinearLayout Box, TextView Text, Button Action);

/// <summary>The widget's top as it will show (<see cref="SettingsScreen.Preview"/>).</summary>
internal sealed record Preview(LinearLayout Card, TextView Title, TextView More, string Fuel)
{
    public void Show(string title, string? more)
    {
        Title.Text = title;
        More.Text = more ?? "";
        More.Visibility = more is null ? ViewStates.Gone : ViewStates.Visible;
        // TalkBack reads the card as one: all of it.
        Card.ContentDescription = more is null ? $"{title}, {Fuel}" : $"{title}, {Fuel}. {more}";
    }
}
