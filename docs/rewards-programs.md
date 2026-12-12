# Rewards programs

[Essence](../README.md) › [Documentation](README.md)

Some stations take off a few cents a litre at the pump for a membership or a linked card. That can change which station
is really the cheapest, so Best near you and Best on the way count the ones the driver says they have. Points programs
are worth about 1 to 2.5¢/L, redeemed later. They're only named on a station's card.

The catalog is [RewardPrograms.cs](../src/Essence.Contracts/RewardPrograms.cs), shared by the API and the app. Programs
change: see [Keeping it current](#keeping-it-current).

## In the app

**Settings → Features → Cards and memberships** opens a pane of its own (`MembershipsPanel`, `?view=memberships`, over
Settings) with the driver's choices, the same for every car (`Memberships`, kept as `essence.memberships`). Its row in
Settings names those turned on.

- **I'm a Costco member**: without it, Costco is left out. It used to be a setting of each car. On the first start of a
  version with this pane, a driver is a member if any of their cars said so (`Memberships.MigrateAsync`, run before the
  cars are read).
- **The discounts at the pump** below, one switch each. A discount past its last day goes from the list and isn't counted.

Best near you and Best on the way send the ids of those still offered in `discounts=` (see the [API](api.md)). Each
station is then ranked at its price less what it takes off. The hero shows that price, with a line like "154.9 posted, 3¢
off with CAA-Québec". Rows, tiles and the map's Best chip show "−3¢", the sentence comparing with the closest says
"159.9 with RBC", and the info bubble names the discounts the answer counted. The amounts come from the answer
(`postedPriceCents` less `priceCents`), and the names from the answer's `discounts`: an older server counts none, and the
app then says none. The widgets ask the same as the app, and say "3¢ off with CAA-Québec" after their line.

Some prices stay as posted: the map's pins (a ranked station's too), a station's details, the price history, the trends,
and the price alerts. An alert's price is what the pump says. A station's details name the programs it takes ("Rewards:
Scene+ · CAA-Québec −3¢").

Going back to a version before this group (rolling the web image back) loses Costco for the cars saved since: that version
reads Costco from each car, and the cars are saved without it now. Coming back keeps the choice made in Settings, not one
made in the older version meanwhile.

## The programs

As of December 2026. A program is matched to a station by the station's brand, as the Régie's feed writes it.

### Discounts at the pump (counted)

| Id | What | Where | Until |
|---|---|---|---|
| `caa-quebec` | A CAA-Québec member's card, shown at the pump: 3¢/L. It adds to Scene+. | Shell | 2027-02-28 |
| `rbc-petro-points` | An RBC card linked to Petro-Points, paid with: 3¢/L, plus 20% more points. | Petro-Canada | |
| `cibc-journie` | A CIBC card linked to Journie, paid with: 3¢/L. | Ultramar, except where the store is a Couche-Tard | |

About Journie, which is shown with `cibc-journie` and its points:

- **Couche-Tard stores:** in December 2026, journie.ca's locator marked 11 of Québec's 370 Ultramar stations as not
  taking Journie (`serviceLoyaltyBrand` on the forecourt). Seven of them have a Couche-Tard store, and the feed names
  those "COUCHE-TARD INC". Any station named after Couche-Tard ("COUCHE-TARD INC", "Couche-Tard #140"…) is left out,
  which excludes exactly those seven. The locator's flag would be exact but would need a per-station table.
- **Crevier:** its stations are on the same locator, but 76 of 77 don't take Journie, so Crevier isn't counted.

### Points (named only)

| Id | Where | Worth, without a card |
|---|---|---|
| `petro-points` | Petro-Canada, Canadian Tire (Essence+) | 10 points/L ≈ 1¢/L; Platinum (1,000 L a quarter) +50% |
| `triangle` | Canadian Tire (Essence+), Petro-Canada | CT Money; a Triangle Mastercard gives 5¢/L (7¢ on premium) |
| `pc-optimum` | Esso, Mobil | 10 points/L = 1¢/L; PC Mastercard 30 points/L, Insiders up to 70 |
| `scene-plus` | Shell | 1 point/L ≈ 1¢/L; Scotiabank or Tangerine up to 10¢/L |
| `journie` | Ultramar, except at Couche-Tard stores | 1 point/L; 300 points = 7¢/L on one fill of up to 100 L |
| `irving-rewards` | Irving | 3¢/L on a fill after every 150 L, for 90 days |
| `sonic` | Sonic | 10 points per $; 1,000 points = $1.50 off gas |

Not included:

- **Proxi Extra** (Harnois Énergies) goes by the store, not the gas brand.
- **Couche-Tard** has no program at the pump, only one-day promotions.
- **Costco's** 2% Executive reward excludes gas in Québec.

## Keeping it current

Look again when:

- **CAA-Québec:** its Shell discount ends on February 28, 2027. Extend `Until` if it's renewed.
- **Journie:** Sunoco moves it to a new platform in early 2027, so the discount or the Couche-Tard rule may change.
- **Irving:** Couche-Tard is buying Irving's Québec stations (announced on October 9, 2026), so their brand and program may
  change.
- **Petro-Canada:** a WestJet partnership is planned for early 2027 (points, so not counted).

To add a discount, add an entry to `RewardPrograms.Discounts` and its strings in `Strings.resx` and `Strings.fr.resx`:
`Discount_<id>` and `DiscountHelp_<id>`, plus `Reward_<id>` when its name needs translating. An older server skips an id
it doesn't know, so the app can ship first. To retire one, set its `Until`; keep the entry so the switch's id still
means something.

Sources: [CAA-Québec × Shell](https://www.caaquebec.com/en/member-benefits/rabais-dollars-caa/shell),
[CIBC × Journie terms](https://www.cibc.com/content/dam/personal_banking/credit_cards/PDF/cibc-journie-rewards-program-en.pdf),
[Petro-Points](https://www.petro-canada.ca/en/personal/about-petro-points),
[Esso × PC Optimum](https://www.esso.ca/en-ca/pc-optimum-rewards),
[Shell × Scene+](https://www.shell.ca/en_ca/drivers/loyalty-and-payment/partners/scene.html),
[Irving Rewards](https://www.irvingoil.com/en-CA/on-the-road/irving-rewards-faq),
[Sonic](https://energiesonic.com/en/recompenses/),
[Milesopedia's guide](https://milesopedia.com/guides/tutoriels/economiser-gagner-points-miles-station-service/).
