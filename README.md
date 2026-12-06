<p align="center">
  <img src="SolarExpanse.AccurateAccounting.png" alt="Accurate Accounting — retro-futurist poster" width="512">
</p>

# Accurate Accounting

A BepInEx 5 / Harmony mod for **Solar Expanse** that corrects several mistakes in
the game's income accounting: the upkeep tooltip's income units, communication
satellite double counting, research upkeep being charged to every company from
the player's research slot, the player buy-warning using another company's
three-month cost, and daily income missing from the end-game "money earned"
statistic.

Every fix is independent and can be switched off in the config, so a fix that
does not behave as expected can be isolated without removing the mod.

## The fixes

1. **Upkeep tooltip income units** — the tooltip prints the game's per-day
   `IncomeSummary` next to monthly expenses and a monthly balance. The Income,
   Colonists and Communication Satellites lines are therefore 30x too small.
   The mod scales the tooltip copy to a month; the stored summary is untouched,
   so other mods that read it keep the game's original value.
2. **Communication satellite income sharing** — a comm-sat facility is paid the
   income of the whole body's coverage. Two separate comm-sat facilities over
   one body are each paid the full amount. The mod pays each facility its
   capacity share of that pool, so the total equals the single-facility value.
3. **Research upkeep per company** — `ObjectInfoManager` reads the *player's*
   `ResearchManager` inside the per-company cost loop, so every AI company is
   charged the player's research upkeep (and AI costs change when the player
   starts or stops research). The mod uses the company being calculated.
4. **Player buy-warning cost** — `EconomySystem.LastCalcualteThreeMonthsCost` is
   one field written for every company in the daily loop, and the buy-offer
   dialog reads it as the player's cost. The mod recomputes it from the
   player's own daily cost after the loop.
5. **End-game "money earned"** — daily income is added with
   `AddMoney(income)` (the default `registerProfit: false`), so colonist and
   comm-sat income never reaches `TotalProfit`. The mod registers that income.

## Requirements

- Solar Expanse (Steam), built and tested against 0.26.12.2.15.
- **BepInEx 5** (Windows x64 build; tested with 5.4.23.6).

The mod references the game's own `Assembly-CSharp.dll` at build time and is
tied to that game version; the checks fail closed (the game keeps its vanilla
behaviour and a warning is logged) if a patch target is missing.

## Install

1. Close the game.
2. Copy `SolarExpanse.AccurateAccounting.dll` into
   `<Solar Expanse>/BepInEx/plugins/AccurateAccounting/`.
3. Start the game and check `BepInEx/LogOutput.log` for:

   ```
   [Info   :Accurate Accounting] Accurate Accounting 1.0.0 loaded; 5 of 5 fix(es) applied.
   ```

`5 of 5` means every patch installed. If a line says a target was not found,
that fix was skipped (usually a game version mismatch).

## Config

Start the game once, then edit
`BepInEx/config/jason.solarexpanse.accurateaccounting.cfg`:

```ini
[General]
Enabled = true

[Fixes]
UpkeepTooltipMonthlyIncome = true
CommSatIncomeSharing = true
ResearchCostPerCompany = true
PlayerBuyWarningCost = true
MoneyEarnedIncludesIncome = true

[Debug]
Verbose = false
```

Set `Verbose = true` to log each successfully patched method.

## What to check in game

- Hover the upkeep/money area: the Income total and the Colonists /
  Communication Satellites lines should now be in the same monthly units as
  Expenses and the Monthly balance.
- With two separate comm-sat facilities over one body, the combined
  Communication Satellites income should no longer jump to roughly double when
  the second facility is completed; each facility is paid its share.
- AI companies no longer change cost when the player starts or stops research.
- Buying an expensive offer while low on cash warns using the player's own
  three-month cost.

## Build

```bash
./build.sh
```

Requires the .NET SDK and a Solar Expanse install containing BepInEx 5 and
`Assembly-CSharp.dll`. Set `DOTNET=/path/to/dotnet` if the SDK is not on
`PATH`. The build copies the DLL into
`<game>/BepInEx/plugins/AccurateAccounting/`.

## Steam Workshop

Workshop page: <https://steamcommunity.com/sharedfiles/filedetails/?id=3851963567>

Upload from the in-game console on the title/main-menu screen:

```
SendToWorkshop jason.solarexpanse.accurateaccounting "BepInEx;Fixes"
```

For later updates, pass the Workshop ID as the third argument:

```
SendToWorkshop jason.solarexpanse.accurateaccounting "BepInEx;Fixes" 3851963567
```

> **The open console swallows every mouse click.** Close it with the **X in
> its upper-left corner** before clicking the uploader's OK button.

The in-game uploader only writes the version number, so the Workshop
description is maintained by hand from [`workshop_description.txt`](workshop_description.txt).

## License and credits

The plugin's own code is MIT licensed (see `LICENSE`). BepInEx and Harmony are
compile-time references and are not redistributed here; see
`THIRD_PARTY_NOTICES.md`.

Solar Expanse and all related content are © SpaceOps. This is an unofficial
fan-made mod with no affiliation with or endorsement from SpaceOps. All rights
to the game and its assets remain with them.

Repository: <https://github.com/Grokent/accurate_accounting>
