using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;

namespace CsvMod;

public static class CsvManager
{
    private static string _dataDir = "";
    private static FileSystemWatcher? _watcher;
    private static Timer? _debounceTimer;

    // Canonical entity references (keyed by class name)
    private static readonly Dictionary<string, CardModel> _cards = new();
    private static readonly Dictionary<string, PotionModel> _potions = new();
    private static readonly Dictionary<string, RelicModel> _relics = new();

    // Original values cached at startup (for restore-on-reload)
    private static readonly Dictionary<string, Dictionary<string, decimal>> _origCardVars = new();
    private static readonly Dictionary<string, Dictionary<string, decimal>> _origPotionVars = new();
    private static readonly Dictionary<string, Dictionary<string, decimal>> _origRelicVars = new();
    private static readonly Dictionary<string, CardType> _origCardTypes = new();
    private static readonly Dictionary<string, CardRarity> _origCardRarities = new();
    private static readonly Dictionary<string, TargetType> _origCardTargets = new();
    private static readonly Dictionary<string, int> _origCardCosts = new();
    private static readonly Dictionary<string, PotionRarity> _origPotionRarities = new();
    private static readonly Dictionary<string, PotionUsage> _origPotionUsages = new();
    private static readonly Dictionary<string, TargetType> _origPotionTargets = new();
    private static readonly Dictionary<string, RelicRarity> _origRelicRarities = new();

    // Reflection for clearing cached CardEnergyCost
    private static readonly FieldInfo? s_energyCostField = typeof(CardModel)
        .GetField("_energyCost", BindingFlags.NonPublic | BindingFlags.Instance);

    // ═══════════════════════════════════════════════════════════
    // Initialization
    // ═══════════════════════════════════════════════════════════

    public static void Initialize()
    {
        _dataDir = GetDataDir();
        Directory.CreateDirectory(_dataDir);
        ModEntry.WriteLog($"Data directory: {_dataDir}");

        CacheEntities();

        var cardsPath = Path.Combine(_dataDir, "cards.csv");
        var potionsPath = Path.Combine(_dataDir, "potions.csv");
        var relicsPath = Path.Combine(_dataDir, "relics.csv");

        if (!File.Exists(cardsPath)) ExportCards(cardsPath);
        if (!File.Exists(potionsPath)) ExportPotions(potionsPath);
        if (!File.Exists(relicsPath)) ExportRelics(relicsPath);

        ImportAll();
        ApplyManualPatches();
        StartWatcher();

        Log.Warn($"[CsvMod] Ready! CSV files at: {_dataDir}");
        ModEntry.WriteLog("CSV system ready!");
    }

    private static string GetDataDir()
    {
        var dllPath = Assembly.GetExecutingAssembly().Location;
        if (!string.IsNullOrEmpty(dllPath))
        {
            var dir = Path.GetDirectoryName(dllPath);
            if (!string.IsNullOrEmpty(dir))
                return dir;
        }
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CsvMod");
    }

    // ═══════════════════════════════════════════════════════════
    // Entity caching
    // ═══════════════════════════════════════════════════════════

    private static void CacheEntities()
    {
        // Cards
        foreach (var card in ModelDb.AllCards)
        {
            var key = card.GetType().Name;
            if (_cards.ContainsKey(key)) continue;
            _cards[key] = card;

            _origCardTypes[key] = card.Type;
            _origCardRarities[key] = card.Rarity;
            _origCardTargets[key] = card.TargetType;
            try { _origCardCosts[key] = card.EnergyCost.Canonical; } catch { }

            var vars = new Dictionary<string, decimal>();
            foreach (var kvp in card.DynamicVars)
                vars[kvp.Key] = kvp.Value.BaseValue;
            _origCardVars[key] = vars;
        }

        // Potions
        foreach (var pot in ModelDb.AllPotions)
        {
            var key = pot.GetType().Name;
            if (_potions.ContainsKey(key)) continue;
            _potions[key] = pot;

            _origPotionRarities[key] = pot.Rarity;
            _origPotionUsages[key] = pot.Usage;
            _origPotionTargets[key] = pot.TargetType;

            var vars = new Dictionary<string, decimal>();
            foreach (var kvp in pot.DynamicVars)
                vars[kvp.Key] = kvp.Value.BaseValue;
            _origPotionVars[key] = vars;
        }

        // Relics
        foreach (var relic in ModelDb.AllRelics)
        {
            var key = relic.GetType().Name;
            if (_relics.ContainsKey(key)) continue;
            _relics[key] = relic;

            _origRelicRarities[key] = relic.Rarity;

            var vars = new Dictionary<string, decimal>();
            foreach (var kvp in relic.DynamicVars)
                vars[kvp.Key] = kvp.Value.BaseValue;
            _origRelicVars[key] = vars;
        }

        ModEntry.WriteLog($"Cached {_cards.Count} cards, {_potions.Count} potions, {_relics.Count} relics");
    }

    // ═══════════════════════════════════════════════════════════
    // CSV Export
    // ═══════════════════════════════════════════════════════════

    private static void ExportCards(string path)
    {
        var allVarNames = new SortedSet<string>();
        foreach (var card in _cards.Values)
            foreach (var kvp in card.DynamicVars)
                allVarNames.Add(kvp.Key);
        var varCols = allVarNames.ToList();

        using var sw = new StreamWriter(path, false, new UTF8Encoding(true));

        // Header
        sw.Write("ClassName,Type,Rarity,EnergyCost,TargetType,Keywords");
        foreach (var name in varCols)
            sw.Write($",{CsvEscape(name)}");
        sw.WriteLine();

        // Rows
        foreach (var key in _cards.Keys.OrderBy(k => k))
        {
            var card = _cards[key];
            var keywords = "";
            try { keywords = string.Join(";", card.Keywords.Select(k => k.ToString())); } catch { }
            var cost = 0;
            try { cost = card.EnergyCost.Canonical; } catch { }

            sw.Write($"{CsvEscape(key)},{card.Type},{card.Rarity},{cost},{card.TargetType},{CsvEscape(keywords)}");

            foreach (var varName in varCols)
            {
                if (card.DynamicVars.TryGetValue(varName, out var dv))
                    sw.Write($",{dv.BaseValue.ToString(CultureInfo.InvariantCulture)}");
                else
                    sw.Write(",");
            }
            sw.WriteLine();
        }

        ModEntry.WriteLog($"Exported {_cards.Count} cards ({varCols.Count} dynamic var columns) to cards.csv");
    }

    private static void ExportPotions(string path)
    {
        var allVarNames = new SortedSet<string>();
        foreach (var pot in _potions.Values)
            foreach (var kvp in pot.DynamicVars)
                allVarNames.Add(kvp.Key);
        var varCols = allVarNames.ToList();

        using var sw = new StreamWriter(path, false, new UTF8Encoding(true));

        sw.Write("ClassName,Rarity,Usage,TargetType");
        foreach (var name in varCols)
            sw.Write($",{CsvEscape(name)}");
        sw.WriteLine();

        foreach (var key in _potions.Keys.OrderBy(k => k))
        {
            var pot = _potions[key];
            sw.Write($"{CsvEscape(key)},{pot.Rarity},{pot.Usage},{pot.TargetType}");

            foreach (var varName in varCols)
            {
                if (pot.DynamicVars.TryGetValue(varName, out var dv))
                    sw.Write($",{dv.BaseValue.ToString(CultureInfo.InvariantCulture)}");
                else
                    sw.Write(",");
            }
            sw.WriteLine();
        }

        ModEntry.WriteLog($"Exported {_potions.Count} potions to potions.csv");
    }

    private static void ExportRelics(string path)
    {
        var allVarNames = new SortedSet<string>();
        foreach (var relic in _relics.Values)
            foreach (var kvp in relic.DynamicVars)
                allVarNames.Add(kvp.Key);
        var varCols = allVarNames.ToList();

        using var sw = new StreamWriter(path, false, new UTF8Encoding(true));

        sw.Write("ClassName,Rarity");
        foreach (var name in varCols)
            sw.Write($",{CsvEscape(name)}");
        sw.WriteLine();

        foreach (var key in _relics.Keys.OrderBy(k => k))
        {
            var relic = _relics[key];
            sw.Write($"{CsvEscape(key)},{relic.Rarity}");

            foreach (var varName in varCols)
            {
                if (relic.DynamicVars.TryGetValue(varName, out var dv))
                    sw.Write($",{dv.BaseValue.ToString(CultureInfo.InvariantCulture)}");
                else
                    sw.Write(",");
            }
            sw.WriteLine();
        }

        ModEntry.WriteLog($"Exported {_relics.Count} relics to relics.csv");
    }

    // ═══════════════════════════════════════════════════════════
    // CSV Import
    // ═══════════════════════════════════════════════════════════

    private static void ImportAll()
    {
        ImportCards();
        ImportPotions();
        ImportRelics();
    }

    private static void ImportCards()
    {
        var path = Path.Combine(_dataDir, "cards.csv");
        if (!File.Exists(path)) return;

        var lines = ReadFileWithRetry(path);
        if (lines.Length < 2) return;

        var headers = ParseCsvLine(lines[0]);
        var colMap = BuildColumnMap(headers);

        int nameIdx = ColIdx(colMap, "ClassName");
        if (nameIdx < 0) return;
        int typeIdx = ColIdx(colMap, "Type");
        int rarityIdx = ColIdx(colMap, "Rarity");
        int costIdx = ColIdx(colMap, "EnergyCost");
        int targetIdx = ColIdx(colMap, "TargetType");

        var fixedCols = new HashSet<string> { "ClassName", "Type", "Rarity", "EnergyCost", "TargetType", "Keywords" };
        var varCols = colMap.Where(kv => !fixedCols.Contains(kv.Key)).ToList();

        int overrideCount = 0;

        for (int row = 1; row < lines.Length; row++)
        {
            if (string.IsNullOrWhiteSpace(lines[row])) continue;
            var fields = ParseCsvLine(lines[row]);
            if (nameIdx >= fields.Length) continue;
            var className = fields[nameIdx].Trim();

            if (!_cards.TryGetValue(className, out var card)) continue;
            bool changed = false;

            // Enum property overrides (only if different from original)
            if (typeIdx >= 0 && typeIdx < fields.Length
                && Enum.TryParse<CardType>(fields[typeIdx].Trim(), true, out var type)
                && _origCardTypes.TryGetValue(className, out var origType) && origType != type)
            {
                OverrideStore.SetCardType(className, type);
                changed = true;
            }

            if (rarityIdx >= 0 && rarityIdx < fields.Length
                && Enum.TryParse<CardRarity>(fields[rarityIdx].Trim(), true, out var rarity)
                && _origCardRarities.TryGetValue(className, out var origRarity) && origRarity != rarity)
            {
                OverrideStore.SetCardRarity(className, rarity);
                changed = true;
            }

            if (costIdx >= 0 && costIdx < fields.Length
                && int.TryParse(fields[costIdx].Trim(), out var cost)
                && _origCardCosts.TryGetValue(className, out var origCost) && origCost != cost)
            {
                OverrideStore.SetCardCost(className, cost);
                s_energyCostField?.SetValue(card, null); // Clear cached cost
                changed = true;
            }

            if (targetIdx >= 0 && targetIdx < fields.Length
                && Enum.TryParse<TargetType>(fields[targetIdx].Trim(), true, out var target)
                && _origCardTargets.TryGetValue(className, out var origTarget) && origTarget != target)
            {
                OverrideStore.SetCardTarget(className, target);
                changed = true;
            }

            // DynamicVar overrides
            if (_origCardVars.TryGetValue(className, out var origVars))
            {
                foreach (var (varName, colIdx) in varCols)
                {
                    if (colIdx >= fields.Length) continue;
                    var field = fields[colIdx].Trim();
                    if (string.IsNullOrEmpty(field)) continue;
                    if (!decimal.TryParse(field, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)) continue;

                    if (origVars.TryGetValue(varName, out var origVal) && origVal != value)
                    {
                        if (card.DynamicVars.TryGetValue(varName, out var dv))
                        {
                            dv.BaseValue = value;
                            changed = true;
                        }
                    }
                }
            }

            if (changed) overrideCount++;
        }

        if (overrideCount > 0)
            ModEntry.WriteLog($"cards.csv: {overrideCount} entities with overrides");
    }

    private static void ImportPotions()
    {
        var path = Path.Combine(_dataDir, "potions.csv");
        if (!File.Exists(path)) return;

        var lines = ReadFileWithRetry(path);
        if (lines.Length < 2) return;

        var headers = ParseCsvLine(lines[0]);
        var colMap = BuildColumnMap(headers);

        int nameIdx = ColIdx(colMap, "ClassName");
        if (nameIdx < 0) return;
        int rarityIdx = ColIdx(colMap, "Rarity");
        int usageIdx = ColIdx(colMap, "Usage");
        int targetIdx = ColIdx(colMap, "TargetType");

        var fixedCols = new HashSet<string> { "ClassName", "Rarity", "Usage", "TargetType" };
        var varCols = colMap.Where(kv => !fixedCols.Contains(kv.Key)).ToList();

        int overrideCount = 0;

        for (int row = 1; row < lines.Length; row++)
        {
            if (string.IsNullOrWhiteSpace(lines[row])) continue;
            var fields = ParseCsvLine(lines[row]);
            if (nameIdx >= fields.Length) continue;
            var className = fields[nameIdx].Trim();

            if (!_potions.TryGetValue(className, out var pot)) continue;
            bool changed = false;

            if (rarityIdx >= 0 && rarityIdx < fields.Length
                && Enum.TryParse<PotionRarity>(fields[rarityIdx].Trim(), true, out var rarity)
                && _origPotionRarities.TryGetValue(className, out var origRarity) && origRarity != rarity)
            {
                OverrideStore.SetPotionRarity(className, rarity);
                changed = true;
            }

            if (usageIdx >= 0 && usageIdx < fields.Length
                && Enum.TryParse<PotionUsage>(fields[usageIdx].Trim(), true, out var usage)
                && _origPotionUsages.TryGetValue(className, out var origUsage) && origUsage != usage)
            {
                OverrideStore.SetPotionUsage(className, usage);
                changed = true;
            }

            if (targetIdx >= 0 && targetIdx < fields.Length
                && Enum.TryParse<TargetType>(fields[targetIdx].Trim(), true, out var target)
                && _origPotionTargets.TryGetValue(className, out var origTarget) && origTarget != target)
            {
                OverrideStore.SetPotionTarget(className, target);
                changed = true;
            }

            if (_origPotionVars.TryGetValue(className, out var origVars))
            {
                foreach (var (varName, colIdx) in varCols)
                {
                    if (colIdx >= fields.Length) continue;
                    var field = fields[colIdx].Trim();
                    if (string.IsNullOrEmpty(field)) continue;
                    if (!decimal.TryParse(field, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)) continue;

                    if (origVars.TryGetValue(varName, out var origVal) && origVal != value)
                    {
                        if (pot.DynamicVars.TryGetValue(varName, out var dv))
                        {
                            dv.BaseValue = value;
                            changed = true;
                        }
                    }
                }
            }

            if (changed) overrideCount++;
        }

        if (overrideCount > 0)
            ModEntry.WriteLog($"potions.csv: {overrideCount} entities with overrides");
    }

    private static void ImportRelics()
    {
        var path = Path.Combine(_dataDir, "relics.csv");
        if (!File.Exists(path)) return;

        var lines = ReadFileWithRetry(path);
        if (lines.Length < 2) return;

        var headers = ParseCsvLine(lines[0]);
        var colMap = BuildColumnMap(headers);

        int nameIdx = ColIdx(colMap, "ClassName");
        if (nameIdx < 0) return;
        int rarityIdx = ColIdx(colMap, "Rarity");

        var fixedCols = new HashSet<string> { "ClassName", "Rarity" };
        var varCols = colMap.Where(kv => !fixedCols.Contains(kv.Key)).ToList();

        int overrideCount = 0;

        for (int row = 1; row < lines.Length; row++)
        {
            if (string.IsNullOrWhiteSpace(lines[row])) continue;
            var fields = ParseCsvLine(lines[row]);
            if (nameIdx >= fields.Length) continue;
            var className = fields[nameIdx].Trim();

            if (!_relics.TryGetValue(className, out var relic)) continue;
            bool changed = false;

            if (rarityIdx >= 0 && rarityIdx < fields.Length
                && Enum.TryParse<RelicRarity>(fields[rarityIdx].Trim(), true, out var rarity)
                && _origRelicRarities.TryGetValue(className, out var origRarity) && origRarity != rarity)
            {
                OverrideStore.SetRelicRarity(className, rarity);
                changed = true;
            }

            if (_origRelicVars.TryGetValue(className, out var origVars))
            {
                foreach (var (varName, colIdx) in varCols)
                {
                    if (colIdx >= fields.Length) continue;
                    var field = fields[colIdx].Trim();
                    if (string.IsNullOrEmpty(field)) continue;
                    if (!decimal.TryParse(field, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)) continue;

                    if (origVars.TryGetValue(varName, out var origVal) && origVal != value)
                    {
                        if (relic.DynamicVars.TryGetValue(varName, out var dv))
                        {
                            dv.BaseValue = value;
                            changed = true;
                        }
                    }
                }
            }

            if (changed) overrideCount++;
        }

        if (overrideCount > 0)
            ModEntry.WriteLog($"relics.csv: {overrideCount} entities with overrides");
    }

    // ═══════════════════════════════════════════════════════════
    // Restore originals (called before reimport on CSV change)
    // ═══════════════════════════════════════════════════════════

    private static void RestoreOriginals()
    {
        // Restore card DynamicVars
        foreach (var (key, origVars) in _origCardVars)
        {
            if (!_cards.TryGetValue(key, out var card)) continue;
            foreach (var (varName, origVal) in origVars)
            {
                if (card.DynamicVars.TryGetValue(varName, out var dv))
                    dv.BaseValue = origVal;
            }
        }

        // Clear cached EnergyCost for any cards that had cost overrides
        foreach (var key in OverrideStore.CardCostKeys)
        {
            if (_cards.TryGetValue(key, out var card))
                s_energyCostField?.SetValue(card, null);
        }

        // Restore potion DynamicVars
        foreach (var (key, origVars) in _origPotionVars)
        {
            if (!_potions.TryGetValue(key, out var pot)) continue;
            foreach (var (varName, origVal) in origVars)
            {
                if (pot.DynamicVars.TryGetValue(varName, out var dv))
                    dv.BaseValue = origVal;
            }
        }

        // Restore relic DynamicVars
        foreach (var (key, origVars) in _origRelicVars)
        {
            if (!_relics.TryGetValue(key, out var relic)) continue;
            foreach (var (varName, origVal) in origVars)
            {
                if (relic.DynamicVars.TryGetValue(varName, out var dv))
                    dv.BaseValue = origVal;
            }
        }

        OverrideStore.Clear();
    }

    // ═══════════════════════════════════════════════════════════
    // Update live instances in the current run
    // ═══════════════════════════════════════════════════════════

    private static void UpdateLiveInstances()
    {
        try
        {
            var runManagerType = Type.GetType("MegaCrit.Sts2.Core.Managers.RunManager, sts2") ??
                                 AppDomain.CurrentDomain.GetAssemblies()
                                     .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
                                     .FirstOrDefault(t => t.Name == "RunManager");
            if (runManagerType == null) return;

            var instanceProp = runManagerType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            var instance = instanceProp?.GetValue(null);
            if (instance == null) return;

            var isInProgress = (bool)(runManagerType.GetProperty("IsInProgress")?.GetValue(instance) ?? false);
            if (!isInProgress) return;

            var getState = runManagerType.GetMethod("DebugOnlyGetState");
            var state = getState?.Invoke(instance, null);
            if (state == null) return;

            var playersProp = state.GetType().GetProperty("Players");
            var players = playersProp?.GetValue(state) as System.Collections.IEnumerable;
            if (players == null) return;

            int cardCount = 0;
            int relicCount = 0;
            int potionCount = 0;

            foreach (var player in players)
            {
                // Update deck cards
                var deckProp = player.GetType().GetProperty("Deck");
                var deck = deckProp?.GetValue(player);
                if (deck != null)
                {
                    var cardsProp = deck.GetType().GetProperty("Cards");
                    var cards = cardsProp?.GetValue(deck) as System.Collections.IEnumerable;
                    if (cards != null)
                    {
                        foreach (var card in cards)
                        {
                            if (card is CardModel cm)
                                cardCount += UpdateCardInstance(cm);
                        }
                    }
                }

                // Update combat piles (hand, draw, discard, exhaust)
                var pcsProp = player.GetType().GetProperty("PlayerCombatState");
                var pcs = pcsProp?.GetValue(player);
                if (pcs != null)
                {
                    foreach (var pileName in new[] { "Hand", "DrawPile", "DiscardPile", "ExhaustPile" })
                    {
                        var pileProp = pcs.GetType().GetProperty(pileName);
                        var pile = pileProp?.GetValue(pcs);
                        if (pile == null) continue;
                        var pileCardsProp = pile.GetType().GetProperty("Cards");
                        var pileCards = pileCardsProp?.GetValue(pile) as System.Collections.IEnumerable;
                        if (pileCards == null) continue;
                        foreach (var card in pileCards)
                        {
                            if (card is CardModel cm)
                                cardCount += UpdateCardInstance(cm);
                        }
                    }
                }

                // Update relics
                var relicsProp = player.GetType().GetProperty("Relics");
                var relics = relicsProp?.GetValue(player) as System.Collections.IEnumerable;
                if (relics != null)
                {
                    foreach (var relic in relics)
                    {
                        if (relic is RelicModel rm)
                            relicCount += UpdateRelicInstance(rm);
                    }
                }

                // Update potions
                var potionsProp = player.GetType().GetProperty("Potions");
                var potions = potionsProp?.GetValue(player) as System.Collections.IEnumerable;
                if (potions != null)
                {
                    foreach (var potion in potions)
                    {
                        if (potion is PotionModel pm)
                            potionCount += UpdatePotionInstance(pm);
                    }
                }
            }

            if (cardCount + relicCount + potionCount > 0)
                ModEntry.WriteLog($"Updated live instances: {cardCount} cards, {relicCount} relics, {potionCount} potions");
        }
        catch (Exception ex)
        {
            ModEntry.WriteLog($"UpdateLiveInstances error: {ex.Message}");
        }
    }

    private static int UpdateCardInstance(CardModel card)
    {
        var className = card.GetType().Name;
        int updates = 0;

        // Update DynamicVars
        if (_origCardVars.TryGetValue(className, out var origVars))
        {
            foreach (var (varName, origVal) in origVars)
            {
                if (!card.DynamicVars.TryGetValue(varName, out var dv)) continue;

                // Check CSV override
                if (_cards.TryGetValue(className, out var canonical))
                {
                    if (canonical.DynamicVars.TryGetValue(varName, out var canonDv))
                    {
                        if (dv.BaseValue != canonDv.BaseValue)
                        {
                            dv.BaseValue = canonDv.BaseValue;
                            updates++;
                        }
                    }
                }
            }
        }

        // Energy cost is handled by the EnergyCostPostfix Harmony patch
        return updates > 0 ? 1 : 0;
    }

    private static int UpdateRelicInstance(RelicModel relic)
    {
        var className = relic.GetType().Name;
        if (!_origRelicVars.TryGetValue(className, out var origVars)) return 0;
        if (!_relics.TryGetValue(className, out var canonical)) return 0;

        int updates = 0;
        foreach (var (varName, _) in origVars)
        {
            if (!relic.DynamicVars.TryGetValue(varName, out var dv)) continue;
            if (!canonical.DynamicVars.TryGetValue(varName, out var canonDv)) continue;
            if (dv.BaseValue != canonDv.BaseValue)
            {
                dv.BaseValue = canonDv.BaseValue;
                updates++;
            }
        }
        return updates > 0 ? 1 : 0;
    }

    private static int UpdatePotionInstance(PotionModel potion)
    {
        var className = potion.GetType().Name;
        if (!_origPotionVars.TryGetValue(className, out var origVars)) return 0;
        if (!_potions.TryGetValue(className, out var canonical)) return 0;

        int updates = 0;
        foreach (var (varName, _) in origVars)
        {
            if (!potion.DynamicVars.TryGetValue(varName, out var dv)) continue;
            if (!canonical.DynamicVars.TryGetValue(varName, out var canonDv)) continue;
            if (dv.BaseValue != canonDv.BaseValue)
            {
                dv.BaseValue = canonDv.BaseValue;
                updates++;
            }
        }
        return updates > 0 ? 1 : 0;
    }

    // ═══════════════════════════════════════════════════════════
    // Manual Harmony patches for abstract properties
    // ═══════════════════════════════════════════════════════════

    private static void ApplyManualPatches()
    {
        var harmony = ModEntry.Harmony;
        if (harmony == null) return;

        var potionTypes = _potions.Values.Select(p => p.GetType()).Distinct();
        var relicTypes = _relics.Values.Select(r => r.GetType()).Distinct();

        ManualPatches.ApplyAll(harmony, potionTypes, relicTypes);
    }

    // ═══════════════════════════════════════════════════════════
    // FileSystemWatcher with debounce
    // ═══════════════════════════════════════════════════════════

    private static void StartWatcher()
    {
        _watcher = new FileSystemWatcher(_dataDir, "*.csv")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        _watcher.Changed += OnCsvChanged;
        ModEntry.WriteLog("FileSystemWatcher started");
    }

    private static void OnCsvChanged(object sender, FileSystemEventArgs e)
    {
        // Debounce: wait 500ms after last change event
        _debounceTimer?.Dispose();
        _debounceTimer = new Timer(_ =>
        {
            try
            {
                ModEntry.WriteLog($"Detected change: {e.Name}, reloading all CSVs...");
                RestoreOriginals();
                ImportAll();
                UpdateLiveInstances();
                VisualRefresher.RequestRefresh();
                Log.Warn($"[CsvMod] Reloaded CSV overrides ({e.Name} changed)");
            }
            catch (Exception ex)
            {
                ModEntry.WriteLog($"Reload error: {ex}");
            }
        }, null, 500, Timeout.Infinite);
    }

    // ═══════════════════════════════════════════════════════════
    // CSV Helpers
    // ═══════════════════════════════════════════════════════════

    private static string[] ReadFileWithRetry(string path, int retries = 3)
    {
        for (int i = 0; i < retries; i++)
        {
            try { return File.ReadAllLines(path); }
            catch (IOException) { Thread.Sleep(200); }
        }
        return Array.Empty<string>();
    }

    private static Dictionary<string, int> BuildColumnMap(string[] headers)
    {
        var map = new Dictionary<string, int>();
        for (int i = 0; i < headers.Length; i++)
            map[headers[i].Trim()] = i;
        return map;
    }

    private static int ColIdx(Dictionary<string, int> map, string name)
        => map.TryGetValue(name, out var idx) ? idx : -1;

    private static string CsvEscape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
            return $"\"{value.Replace("\"", "\"\"")}\"";
        return value;
    }

    private static string[] ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }
        fields.Add(current.ToString());

        return fields.ToArray();
    }
}
