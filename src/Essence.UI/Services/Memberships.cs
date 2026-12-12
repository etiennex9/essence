using System.Text.Json;
using System.Text.Json.Serialization;
using Essence.Contracts;

namespace Essence.UI.Services;

/// <summary>
/// The driver's memberships and cards, chosen in Settings → Features and kept through <see cref="IPreferenceStore"/>: the
/// same for every car. Costco (it sells to members only: without, it's left out) and the discounts at the pump
/// (<see cref="RewardPrograms.Discounts"/>), which Best counts at the stations that take them.
/// </summary>
public sealed class Memberships(IPreferenceStore preferences)
{
    public const string StorageKey = "essence.memberships";

    private Task? _loading;

    /// <summary>Raised after a change, including the saved choices coming in.</summary>
    public event Action? Changed;

    /// <summary>A Costco member; false until <see cref="LoadAsync"/> is done.</summary>
    public bool Costco { get; private set; }

    /// <summary>The ids of the discounts the driver has, in <see cref="RewardPrograms.Discounts"/>' order.</summary>
    public IReadOnlyList<string> Discounts { get; private set; } = [];

    /// <summary>The driver has this discount.</summary>
    public bool Has(string id) => Discounts.Contains(id, StringComparer.Ordinal);

    /// <summary>
    /// The driver's discounts still offered today (Québec's date): those Best asks the server to count. One past its last
    /// day stays saved, but isn't sent.
    /// </summary>
    public IReadOnlyList<string> InEffect(TimeProvider time)
    {
        var today = RewardTexts.Today(time);
        return [.. Discounts.Where(id => RewardPrograms.Discount(id)?.IsCurrent(today) == true)];
    }

    /// <summary>
    /// Reads the saved choices once, from the cars' when they were kept there; later calls wait for the same reading.
    /// <see cref="Changed"/> is raised once it's done, not during it: a listener that loads them again (Best near you asks
    /// again) finds them read.
    /// </summary>
    public async Task LoadAsync()
    {
        if (_loading is { } loading)
        {
            await loading;
            return;
        }

        await (_loading = ReadAsync());
        Changed?.Invoke();
    }

    public async Task SetCostcoAsync(bool member)
    {
        await LoadAsync();
        if (member == Costco)
        {
            return;
        }

        Costco = member;
        await WriteAsync();
        Changed?.Invoke();
    }

    /// <summary>The driver has the discount <paramref name="id"/>, or not. An id <see cref="RewardPrograms"/> doesn't know is ignored.</summary>
    public async Task SetDiscountAsync(string id, bool has)
    {
        await LoadAsync();
        if (RewardPrograms.Discount(id) is null || has == Has(id))
        {
            return;
        }

        Discounts = Ordered(has ? [.. Discounts, id] : Discounts.Where(d => d != id));
        await WriteAsync();
        Changed?.Invoke();
    }

    /// <summary>
    /// Costco was a car's setting before it was the driver's: until these choices are saved, a member is one who said so on
    /// any car (<c>costcoMember</c> in the cars kept). Saved at once, so the cars can be written again without it. Done
    /// before the cars are read (<see cref="CarProfiles.LoadAsync"/>), and safe to do again.
    /// </summary>
    public static async Task MigrateAsync(IPreferenceStore preferences)
    {
        if (await preferences.GetAsync(StorageKey) is { Length: > 0 })
        {
            return;
        }

        var member = false;
        if (await preferences.GetAsync(CarProfiles.StorageKey) is { Length: > 0 } cars)
        {
            try
            {
                using var json = JsonDocument.Parse(cars);
                member = json.RootElement.ValueKind == JsonValueKind.Array
                    && json.RootElement.EnumerateArray().Any(car =>
                        car.ValueKind == JsonValueKind.Object
                        && car.TryGetProperty("costcoMember", out var costco)
                        && costco.ValueKind == JsonValueKind.True);
            }
            catch (JsonException)
            {
                // Unreadable cars aren't read either (CarProfiles): no member.
            }
        }

        await preferences.SetAsync(StorageKey, Serialize(new SavedMemberships(member, [])));
    }

    private async Task ReadAsync()
    {
        await MigrateAsync(preferences);
        SavedMemberships? saved;
        try
        {
            saved = JsonSerializer.Deserialize(await preferences.GetAsync(StorageKey) ?? "", MembershipsJsonContext.Default.SavedMemberships);
        }
        catch (JsonException)
        {
            saved = null;
        }

        Costco = saved?.Costco ?? false;
        Discounts = Ordered(saved?.Discounts ?? []);
    }

    /// <summary>The ids the catalog knows, each once, in its order.</summary>
    private static string[] Ordered(IEnumerable<string?> ids)
    {
        var set = ids.OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. RewardPrograms.Discounts.Select(d => d.Id).Where(set.Contains)];
    }

    private ValueTask WriteAsync() => preferences.SetAsync(StorageKey, Serialize(new SavedMemberships(Costco, [.. Discounts])));

    private static string Serialize(SavedMemberships saved) => JsonSerializer.Serialize(saved, MembershipsJsonContext.Default.SavedMemberships);
}

/// <summary>The choices as kept: <c>{"costco":true,"discounts":["caa-quebec"]}</c>.</summary>
internal sealed record SavedMemberships(bool Costco, List<string?>? Discounts);

/// <summary>Source-generated (trim-safe) serialization of the memberships.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SavedMemberships))]
internal sealed partial class MembershipsJsonContext : JsonSerializerContext;
