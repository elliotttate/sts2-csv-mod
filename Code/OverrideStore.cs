using System.Collections.Concurrent;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Entities.Relics;

namespace CsvMod;

/// <summary>
/// Thread-safe storage for CSV-driven property overrides.
/// Harmony postfixes read from here; CsvManager writes to here.
/// </summary>
public static class OverrideStore
{
    // ── Card overrides ──────────────────────────────────────
    private static readonly ConcurrentDictionary<string, CardType> _cardTypes = new();
    private static readonly ConcurrentDictionary<string, CardRarity> _cardRarities = new();
    private static readonly ConcurrentDictionary<string, TargetType> _cardTargets = new();
    private static readonly ConcurrentDictionary<string, int> _cardCosts = new();

    public static void SetCardType(string k, CardType v) => _cardTypes[k] = v;
    public static bool TryGetCardType(string k, out CardType v) => _cardTypes.TryGetValue(k, out v);

    public static void SetCardRarity(string k, CardRarity v) => _cardRarities[k] = v;
    public static bool TryGetCardRarity(string k, out CardRarity v) => _cardRarities.TryGetValue(k, out v);

    public static void SetCardTarget(string k, TargetType v) => _cardTargets[k] = v;
    public static bool TryGetCardTarget(string k, out TargetType v) => _cardTargets.TryGetValue(k, out v);

    public static void SetCardCost(string k, int v) => _cardCosts[k] = v;
    public static bool TryGetCardCost(string k, out int v) => _cardCosts.TryGetValue(k, out v);
    public static ICollection<string> CardCostKeys => _cardCosts.Keys;

    // ── Potion overrides ────────────────────────────────────
    private static readonly ConcurrentDictionary<string, PotionRarity> _potionRarities = new();
    private static readonly ConcurrentDictionary<string, PotionUsage> _potionUsages = new();
    private static readonly ConcurrentDictionary<string, TargetType> _potionTargets = new();

    public static void SetPotionRarity(string k, PotionRarity v) => _potionRarities[k] = v;
    public static bool TryGetPotionRarity(string k, out PotionRarity v) => _potionRarities.TryGetValue(k, out v);

    public static void SetPotionUsage(string k, PotionUsage v) => _potionUsages[k] = v;
    public static bool TryGetPotionUsage(string k, out PotionUsage v) => _potionUsages.TryGetValue(k, out v);

    public static void SetPotionTarget(string k, TargetType v) => _potionTargets[k] = v;
    public static bool TryGetPotionTarget(string k, out TargetType v) => _potionTargets.TryGetValue(k, out v);

    // ── Relic overrides ─────────────────────────────────────
    private static readonly ConcurrentDictionary<string, RelicRarity> _relicRarities = new();

    public static void SetRelicRarity(string k, RelicRarity v) => _relicRarities[k] = v;
    public static bool TryGetRelicRarity(string k, out RelicRarity v) => _relicRarities.TryGetValue(k, out v);

    // ── Bulk operations ─────────────────────────────────────
    public static void Clear()
    {
        _cardTypes.Clear();
        _cardRarities.Clear();
        _cardTargets.Clear();
        _cardCosts.Clear();
        _potionRarities.Clear();
        _potionUsages.Clear();
        _potionTargets.Clear();
        _relicRarities.Clear();
    }
}
