using System;
using System.Linq;
using System.Reflection;
using Godot;

namespace CsvMod;

/// <summary>
/// Static helper that forces NCard nodes to re-render their description text
/// after DynamicVar values change. Uses Callable.CallDeferred to run on main thread.
/// </summary>
public static class VisualRefresher
{
    // Cache the NCard type and UpdateVisuals method via reflection
    private static readonly Type? s_nCardType;
    private static readonly MethodInfo? s_updateVisuals;
    private static readonly PropertyInfo? s_displayingPile;

    static VisualRefresher()
    {
        try
        {
            s_nCardType = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(a => { try { return a.GetTypes(); } catch { return Array.Empty<Type>(); } })
                .FirstOrDefault(t => t.FullName == "MegaCrit.Sts2.Core.Nodes.Cards.NCard");

            if (s_nCardType != null)
            {
                s_updateVisuals = s_nCardType.GetMethod("UpdateVisuals",
                    BindingFlags.Public | BindingFlags.Instance);
                s_displayingPile = s_nCardType.GetProperty("DisplayingPile",
                    BindingFlags.Public | BindingFlags.Instance);
                ModEntry.WriteLog($"VisualRefresher: Found NCard type, UpdateVisuals={s_updateVisuals != null}, DisplayingPile={s_displayingPile != null}");
            }
            else
            {
                ModEntry.WriteLog("VisualRefresher: NCard type not found");
            }
        }
        catch (Exception ex)
        {
            ModEntry.WriteLog($"VisualRefresher init error: {ex.Message}");
        }
    }

    /// <summary>
    /// Schedule a visual refresh on the main thread.
    /// </summary>
    public static void RequestRefresh()
    {
        try
        {
            // CallDeferred ensures this runs on the main thread next frame
            Callable.From(DoRefresh).CallDeferred();
        }
        catch (Exception ex)
        {
            ModEntry.WriteLog($"RequestRefresh error: {ex.Message}");
        }
    }

    private static void DoRefresh()
    {
        if (s_nCardType == null || s_updateVisuals == null) return;

        try
        {
            var sceneTree = Engine.GetMainLoop() as SceneTree;
            var root = sceneTree?.Root;
            if (root == null) return;

            int refreshed = 0;
            RefreshRecursive(root, ref refreshed);

            if (refreshed > 0)
                ModEntry.WriteLog($"Refreshed {refreshed} card visuals");
        }
        catch (Exception ex)
        {
            ModEntry.WriteLog($"DoRefresh error: {ex.Message}");
        }
    }

    private static void RefreshRecursive(Node node, ref int count)
    {
        if (s_nCardType!.IsInstanceOfType(node))
        {
            try
            {
                // Get the card's current pile type
                var pile = s_displayingPile?.GetValue(node);
                // CardPreviewMode.Normal = 1
                s_updateVisuals!.Invoke(node, new object?[] { pile, 1 });
                count++;
            }
            catch { }
        }

        var childCount = node.GetChildCount();
        for (int i = 0; i < childCount; i++)
        {
            RefreshRecursive(node.GetChild(i), ref count);
        }
    }
}
