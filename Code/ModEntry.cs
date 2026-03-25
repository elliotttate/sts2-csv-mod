using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace CsvMod;

[ModInitializer("Init")]
public static class ModEntry
{
    internal static Harmony? Harmony;

    private static readonly string LogPath = Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
        "CsvMod", "csvmod.log");

    public static void Init()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            WriteLog("=== CsvMod Initializing ===");

            Harmony = new Harmony("com.sts2mcp.csvmod");
            Harmony.PatchAll();
            WriteLog("Harmony patches applied.");

            // Delayed init: wait for game to load pools before enumerating entities
            Task.Run(async () =>
            {
                await Task.Delay(8000);
                try
                {
                    CsvManager.Initialize();
                }
                catch (Exception ex)
                {
                    WriteLog($"CsvManager init failed: {ex}");
                    Log.Error($"[CsvMod] Init failed: {ex.Message}");
                }
            });

            Log.Warn("[CsvMod] Loaded! CSV system will be ready in a few seconds.");
            WriteLog("=== CsvMod Loaded ===");
        }
        catch (Exception ex)
        {
            Log.Error($"[CsvMod] Init failed: {ex}");
            WriteLog($"INIT ERROR: {ex}");
        }
    }

    public static void WriteLog(string message)
    {
        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {message}\n");
        }
        catch
        {
            // Silently ignore log failures
        }
    }
}
