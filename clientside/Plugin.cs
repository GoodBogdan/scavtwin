using System;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Patching;

namespace ScavTwinClient;

[BepInPlugin("com.goodbogdan.scavtwin.client", "ScavTwin Client", "1.0.0")]
[BepInDependency("com.sptushonka.core", "~5.0.0")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;

    public override void Load()
    {
        Logger = Log;
        new RaidStartPatch().Enable();
    }
}

// Runs when a raid starts, before the game prepares it
public class RaidStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.LocalGameMatching));
    }

    [PatchPrefix]
    public static void Prefix(TarkovApplication __instance)
    {
        try
        {
            var scav = __instance.Session?.ProfileOfPet;
            if (scav == null)
            {
                return;
            }

            // Waits for the answer, so the values are in place before the raid loads
            var response = Task.Run(() => RequestHandler.HttpClient.GetAsync("/scavtwin/scav"));
            Apply(scav, Encoding.UTF8.GetString(response.GetAwaiter().GetResult()));
        }
        catch (Exception e)
        {
            // Never stop the raid from starting
            Plugin.Logger.LogError($"Scav update failed: {e}");
        }
    }

    // Values are only ever raised, so progress earned in a running scav raid is never undone
    private static void Apply(Profile scav, string json)
    {
        using var document = JsonDocument.Parse(json);

        // Follows DebugLogging in the server mod's config.json
        var debug = document.RootElement.TryGetProperty("debugLogging", out var flag) && flag.GetBoolean();

        if (document.RootElement.TryGetProperty("experience", out var experience) && experience.GetInt32() > scav.Info.Experience)
        {
            if (debug)
            {
                Plugin.Logger.LogInfo($"Scav Experience {scav.Info.Experience} -> {experience.GetInt32()}");
            }

            scav.Info.Experience = experience.GetInt32();
        }

        if (!document.RootElement.TryGetProperty("skills", out var skills))
        {
            return;
        }

        foreach (var entry in skills.EnumerateObject())
        {
            if (!Enum.TryParse<ESkillId>(entry.Name, out var id) || !scav.Skills.TryGetSkill(id, out var skill))
            {
                continue;
            }

            var progress = (float)entry.Value.GetDouble();
            if (progress > skill.Current + 0.01f)
            {
                if (debug)
                {
                    Plugin.Logger.LogInfo($"Scav {entry.Name} {skill.Current:0.##} -> {progress:0.##}");
                }

                skill.SetCurrent(progress, true);
            }
        }
    }
}
