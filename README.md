# CSV Data Override — Slay the Spire 2 Mod

A mod for Slay the Spire 2 that exports all cards, potions, and relics to CSV files and lets you live-edit their values. Change a number in the CSV, save the file, and the game updates **instantly** — no restart required. Card text on screen refreshes in real-time, even mid-combat.

![Deal 1000 damage](https://github.com/user-attachments/assets/placeholder.png)

## Features

- **Full data export** — All 649 cards (with 147 numeric columns), 72 potions, and 322 relics exported to `cards.csv`, `potions.csv`, and `relics.csv`
- **Live hot-reload** — FileSystemWatcher detects CSV saves and applies changes within ~500ms
- **Real-time visual refresh** — Card text on screen updates immediately after CSV edit, even mid-combat
- **DynamicVar overrides** — Modify any numeric value: Damage, Block, Heal, power amounts, and 140+ other dynamic variables
- **Energy cost overrides** — Change card costs (including to 0) via Harmony patching of the CardEnergyCost system
- **Property overrides** — Change card Type, Rarity, TargetType; potion Rarity, Usage, TargetType; relic Rarity
- **Live instance updates** — Changes apply to cards already in your hand, deck, draw pile, discard pile, and exhaust pile
- **Clean restore** — Original values are cached at startup; reverting CSV values restores originals correctly
- **No crashes** — Tested extensively with extreme values (0 cost, 999 damage), rapid CSV edits, mid-combat changes, and value reverts

## Installation

### From Release (recommended)

1. Download the latest release ZIP
2. Extract the `csvmod` folder to your game's `mods/` directory:
   ```
   Slay the Spire 2/mods/csvmod/
   ├── CsvMod.dll
   ├── CsvMod.pdb
   └── mod_manifest.json
   ```
3. Launch the game — CSV files are generated automatically on first load

### From Source

1. Clone this repo
2. Set the `STS2_GAME_DIR` environment variable to your game install path
3. Build: `dotnet build -c Debug`
4. Copy `bin/Debug/net9.0/CsvMod.dll`, `CsvMod.pdb`, and `mod_manifest.json` to `{game_dir}/mods/csvmod/`

## Usage

1. **Launch the game** — Wait ~8 seconds after reaching the main menu for the mod to initialize
2. **Find the CSV files** — Located in the mod's install directory: `{game_dir}/mods/csvmod/`
   - `cards.csv` — All cards with Type, Rarity, EnergyCost, TargetType, Keywords, and all DynamicVar columns
   - `potions.csv` — All potions with Rarity, Usage, TargetType, and DynamicVar columns
   - `relics.csv` — All relics with Rarity and DynamicVar columns
3. **Edit values** — Open any CSV in a spreadsheet editor or text editor
4. **Save the file** — Changes are detected and applied automatically
5. **See results** — Card text updates in real-time; play cards to verify new values

### CSV Format

**cards.csv:**
```
ClassName,Type,Rarity,EnergyCost,TargetType,Keywords,Damage,Block,...
StrikeIronclad,Attack,Basic,1,AnyEnemy,,6,,...
DefendIronclad,Skill,Basic,1,Self,,,5,...
Bash,Attack,Basic,2,AnyEnemy,,10,,...
```

**potions.csv:**
```
ClassName,Rarity,Usage,TargetType,Block,Damage,Heal,...
BlockPotion,Common,CombatOnly,AnyPlayer,12,,,...
```

**relics.csv:**
```
ClassName,Rarity,Amount,Block,Damage,...
Anchor,Common,,10,,...
Akabeko,Uncommon,,,,,...
```

### What You Can Modify

| Property | Cards | Potions | Relics | Live Update |
|----------|-------|---------|--------|-------------|
| DynamicVars (Damage, Block, etc.) | Yes | Yes | Yes | Instant |
| Energy Cost | Yes | — | — | Instant |
| Type (Attack/Skill/Power) | Yes | — | — | Instant |
| Rarity | Yes | Yes | Yes | Instant |
| TargetType | Yes | Yes | — | Instant |
| Usage | — | Yes | — | Instant |
| Keywords | Read-only | — | — | — |

### Tips

- **Delete CSVs to regenerate** — If you want fresh defaults (e.g., after a game update), delete the CSV files and restart. They'll be regenerated from current game data.
- **Excel users** — The CSVs use UTF-8 with BOM encoding, which Excel handles well. Save as CSV (not XLSX).
- **Extreme values work** — Setting damage to 999 or cost to 0 won't crash the game.
- **Multiple edits at once** — You can modify many entities in one save. All changes are applied together.

## How It Works

### Architecture

```
csv_mod/
├── Code/
│   ├── ModEntry.cs              — [ModInitializer] entry point, Harmony setup
│   ├── CsvManager.cs            — Export/import/watch/live-update logic
│   ├── OverrideStore.cs         — Thread-safe ConcurrentDictionary storage
│   ├── VisualRefresher.cs       — Forces NCard UI nodes to re-render text
│   └── Patches/
│       └── PropertyPatches.cs   — Harmony postfixes for enum property overrides
├── CsvMod.csproj
├── NuGet.config
└── mod_manifest.json
```

### Override Mechanisms

1. **DynamicVar modification** — Directly sets `BaseValue` on DynamicVar instances (Damage, Block, Heal, power amounts, etc.). The setter automatically updates `PreviewValue` which drives the card description text.

2. **Energy cost patching** — Harmony Postfix on `CardModel.EnergyCost` getter modifies the cached `CardEnergyCost.Canonical` backing field via reflection. Also patches `CardModel.CanonicalEnergyCost` for newly created instances.

3. **Enum property patching** — Harmony Postfix patches on `CardModel.Type`, `CardModel.Rarity`, `CardModel.TargetType` (virtual properties). Manual per-type Harmony patches for `PotionModel` and `RelicModel` abstract property implementations.

4. **Live instance updates** — On CSV change, iterates the active run's player state via `RunManager.Instance.DebugOnlyGetState()` to find and update all card/relic/potion instances in deck, hand, draw pile, discard pile, and exhaust pile.

5. **Visual refresh** — Uses `Callable.From().CallDeferred()` to schedule a scene tree traversal on the main thread. Finds all `NCard` nodes via C# type checking and calls `UpdateVisuals()` to force re-rendering of card description text.

### Hot-Reload Flow

```
CSV saved
  → FileSystemWatcher detects change
  → 500ms debounce timer
  → Restore all entities to original cached values
  → Clear OverrideStore
  → Re-import all CSVs, apply overrides to canonicals
  → Update live instances in current run (deck, hand, piles)
  → Schedule visual refresh on main thread via CallDeferred
  → NCard.UpdateVisuals() re-renders card text
  → Player sees updated values instantly
```

## Requirements

- Slay the Spire 2
- .NET 9.0 (for building from source)

## License

MIT
