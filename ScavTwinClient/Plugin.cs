using System;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using SPT.Common.Http;
using SPT.Reflection.Patching;

namespace ScavTwinClient;

[BepInPlugin("com.goodbogdan.scavtwin", "ScavTwin Client", "1.0.0")]
[BepInDependency("com.SPT.core", "4.1.0")]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log;

    private void Awake()
    {
        Log = Logger;
        new RaidStartPatch().Enable();
    }
}

// Runs when a raid starts, before the game loads it
public class RaidStartPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(TarkovApplication), nameof(TarkovApplication.LoadMapAndData));
    }

    [PatchPrefix]
    public static void Prefix()
    {
        try
        {
            var scav = Singleton<ClientApplication<IEftSession>>.Instance.GetClientBackEndSession()?.ProfileOfPet;
            if (scav == null)
            {
                return;
            }

            // Waits for the answer, so the values are in place before the raid loads
            Apply(scav, RequestHandler.GetJson("/scavtwin/scav"));
        }
        catch (Exception e)
        {
            // Never stop the raid from starting
            Plugin.Log.LogError($"Scav update failed: {e}");
        }
    }

    // Values are only ever raised, so progress earned in a running scav raid is never undone
    private static void Apply(Profile scav, string json)
    {
        var state = JObject.Parse(json);

        // Follows DebugLogging in the server mod's config.json
        var debug = state.Value<bool?>("debugLogging") ?? false;

        var experience = state.Value<int?>("experience") ?? 0;
        if (experience > scav.Info.Experience)
        {
            if (debug)
            {
                Plugin.Log.LogInfo($"Scav Experience {scav.Info.Experience} -> {experience}");
            }

            scav.Info.Experience = experience;
        }

        if (state["skills"] is not JObject skills)
        {
            return;
        }

        foreach (var entry in skills.Properties())
        {
            if (!Enum.TryParse(entry.Name, out ESkillId id))
            {
                continue;
            }

            var skill = scav.Skills.Skills.FirstOrDefault(s => s.Id == id);
            var progress = entry.Value.Value<float>();
            if (skill == null || progress <= skill.Current + 0.01f)
            {
                continue;
            }

            if (debug)
            {
                Plugin.Log.LogInfo($"Scav {entry.Name} {skill.Current:0.##} -> {progress:0.##}");
            }

            skill.SetCurrent(progress, true);
        }
    }
}
