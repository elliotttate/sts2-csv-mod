using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;

namespace CsvMod;

// ═══════════════════════════════════════════════════════════════
// Attributed Harmony patches for CardModel (virtual properties)
// ═══════════════════════════════════════════════════════════════
[HarmonyPatch(typeof(CardModel))]
public static class CardModelPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(CardModel.Type), MethodType.Getter)]
    public static void TypePostfix(CardModel __instance, ref CardType __result)
    {
        if (OverrideStore.TryGetCardType(__instance.GetType().Name, out var v))
            __result = v;
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(CardModel.Rarity), MethodType.Getter)]
    public static void RarityPostfix(CardModel __instance, ref CardRarity __result)
    {
        if (OverrideStore.TryGetCardRarity(__instance.GetType().Name, out var v))
            __result = v;
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(CardModel.TargetType), MethodType.Getter)]
    public static void TargetPostfix(CardModel __instance, ref TargetType __result)
    {
        if (OverrideStore.TryGetCardTarget(__instance.GetType().Name, out var v))
            __result = v;
    }

    // CanonicalEnergyCost is protected virtual — patch by method name
    [HarmonyPostfix]
    [HarmonyPatch("get_CanonicalEnergyCost")]
    public static void CostPostfix(CardModel __instance, ref int __result)
    {
        if (OverrideStore.TryGetCardCost(__instance.GetType().Name, out var v))
            __result = v;
    }

    // EnergyCost returns a cached CardEnergyCost object. We need to modify its
    // Canonical backing field directly since it may already be lazily initialized.
    private static readonly FieldInfo? s_canonicalField =
        typeof(CardEnergyCost).GetField("<Canonical>k__BackingField",
            BindingFlags.NonPublic | BindingFlags.Instance) ??
        typeof(CardEnergyCost).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .FirstOrDefault(f => f.FieldType == typeof(int));

    [HarmonyPostfix]
    [HarmonyPatch(nameof(CardModel.EnergyCost), MethodType.Getter)]
    public static void EnergyCostPostfix(CardModel __instance, CardEnergyCost __result)
    {
        if (__result == null || s_canonicalField == null) return;
        if (OverrideStore.TryGetCardCost(__instance.GetType().Name, out var cost))
        {
            if (__result.Canonical != cost)
                s_canonicalField.SetValue(__result, cost);
        }
    }
}

// ═══════════════════════════════════════════════════════════════
// Manual patches for PotionModel / RelicModel (abstract props)
// These are applied at runtime after enumerating concrete types.
// ═══════════════════════════════════════════════════════════════
public static class ManualPatches
{
    private static readonly HashSet<MethodInfo> s_patched = new();

    // ── Postfix methods (called by Harmony at runtime) ──────

    public static void PotionRarityPostfix(PotionModel __instance, ref PotionRarity __result)
    {
        if (OverrideStore.TryGetPotionRarity(__instance.GetType().Name, out var v))
            __result = v;
    }

    public static void PotionUsagePostfix(PotionModel __instance, ref PotionUsage __result)
    {
        if (OverrideStore.TryGetPotionUsage(__instance.GetType().Name, out var v))
            __result = v;
    }

    public static void PotionTargetPostfix(PotionModel __instance, ref TargetType __result)
    {
        if (OverrideStore.TryGetPotionTarget(__instance.GetType().Name, out var v))
            __result = v;
    }

    public static void RelicRarityPostfix(RelicModel __instance, ref RelicRarity __result)
    {
        if (OverrideStore.TryGetRelicRarity(__instance.GetType().Name, out var v))
            __result = v;
    }

    // ── Apply patches to all concrete types ─────────────────

    public static void ApplyAll(Harmony harmony,
        IEnumerable<Type> potionTypes,
        IEnumerable<Type> relicTypes)
    {
        var potRarity = new HarmonyMethod(typeof(ManualPatches), nameof(PotionRarityPostfix));
        var potUsage = new HarmonyMethod(typeof(ManualPatches), nameof(PotionUsagePostfix));
        var potTarget = new HarmonyMethod(typeof(ManualPatches), nameof(PotionTargetPostfix));
        var relRarity = new HarmonyMethod(typeof(ManualPatches), nameof(RelicRarityPostfix));

        int count = 0;
        foreach (var type in potionTypes)
        {
            if (TryPatch(harmony, type, "Rarity", potRarity)) count++;
            TryPatch(harmony, type, "Usage", potUsage);
            TryPatch(harmony, type, "TargetType", potTarget);
        }

        foreach (var type in relicTypes)
        {
            if (TryPatch(harmony, type, "Rarity", relRarity)) count++;
        }

        ModEntry.WriteLog($"Applied {count} manual property patches ({s_patched.Count} unique methods)");
    }

    private static bool TryPatch(Harmony harmony, Type type, string propName, HarmonyMethod postfix)
    {
        try
        {
            var getter = type.GetProperty(propName)?.GetGetMethod();
            if (getter != null && !getter.IsAbstract && s_patched.Add(getter))
            {
                harmony.Patch(getter, postfix: postfix);
                return true;
            }
        }
        catch (Exception ex)
        {
            ModEntry.WriteLog($"Patch failed: {type.Name}.{propName}: {ex.Message}");
        }
        return false;
    }
}
