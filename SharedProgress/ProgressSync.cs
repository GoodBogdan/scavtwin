using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Servers;

namespace SharedProgress;

[Injectable(InjectionType.Singleton)]
public class ProgressSync(ISptLogger<ProgressSync> logger, SaveServer saveServer, ModHelper modHelper)
{
    public bool DebugLogging => config.Value.DebugLogging;

    // Read once, on the first sync: restart the server after editing config.json
    private readonly Lazy<ModConfig> config = new(() =>
    {
        var modPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        return modHelper.GetJsonDataFromFile<ModConfig>(modPath, "config.json");
    });

    public async Task SyncAsync(MongoId sessionId, CancellationToken cancellationToken)
    {
        // A failure here must never break the game's own request
        try
        {
            if (sessionId.IsEmpty || !saveServer.ProfileExists(sessionId) || saveServer.IsProfileInvalidOrUnloadable(sessionId))
            {
                return;
            }

            var characters = saveServer.GetProfile(sessionId).CharacterData;
            var pmc = characters?.PmcData;
            var scav = characters?.ScavData;

            // Unfinished or wiped profiles have no character data yet
            if (pmc?.Info is null || scav?.Info is null)
            {
                return;
            }

            var changes = new List<string>();
            var settings = config.Value;
            if (settings.SyncLevelAndExperience)
            {
                SyncLevel(pmc, scav, changes);
            }

            if (settings.SyncSkillProgress)
            {
                SyncSkills(pmc, scav, changes);
            }

            if (changes.Count == 0)
            {
                return;
            }

            var name = pmc.Info.Nickname ?? sessionId.ToString();
            if (settings.DebugLogging)
            {
                foreach (var change in changes)
                {
                    logger.Info($"[SharedProgress] {name}: {change}");
                }
            }

            await saveServer.SaveProfileAsync(sessionId, cancellationToken);
            logger.Success($"[SharedProgress] {name}: {changes.Count} value(s) updated and saved");
        }
        catch (Exception e)
        {
            logger.Error($"[SharedProgress] Sync failed for {sessionId}: {e}");
        }
    }

    private static void SyncLevel(PmcData pmc, PmcData scav, List<string> changes)
    {
        var level = Math.Max(pmc.Info!.Level ?? 1, scav.Info!.Level ?? 1);
        var experience = Math.Max(pmc.Info.Experience ?? 0, scav.Info.Experience ?? 0);

        foreach (var (side, data) in new[] { ("PMC", pmc), ("Scav", scav) })
        {
            if ((data.Info!.Level ?? 1) < level)
            {
                changes.Add($"{side} Level {data.Info.Level ?? 1} -> {level}");
                data.Info.Level = level;
            }

            if ((data.Info.Experience ?? 0) < experience)
            {
                changes.Add($"{side} Experience {data.Info.Experience ?? 0} -> {experience}");
                data.Info.Experience = experience;
            }
        }
    }

    private static void SyncSkills(PmcData pmc, PmcData scav, List<string> changes)
    {
        if (pmc.Skills is null || scav.Skills is null)
        {
            return;
        }

        var pmcSkills = (pmc.Skills.Common ?? []).ToList();
        var scavSkills = (scav.Skills.Common ?? []).ToList();

        CopyHigher(pmcSkills, scavSkills, "Scav", changes);
        CopyHigher(scavSkills, pmcSkills, "PMC", changes);

        pmc.Skills.Common = pmcSkills;
        scav.Skills.Common = scavSkills;
    }

    private static void CopyHigher(List<CommonSkill> sourceSkills, List<CommonSkill> targetSkills, string side, List<string> changes)
    {
        foreach (var source in sourceSkills)
        {
            var target = targetSkills.FirstOrDefault(skill => skill.Id == source.Id);
            if (target is null)
            {
                if (source.Progress <= 0)
                {
                    continue;
                }

                target = new CommonSkill { Id = source.Id, LastAccess = source.LastAccess };
                targetSkills.Add(target);
            }

            // Progress is the skill's total: 100 points per level
            if (source.Progress > target.Progress)
            {
                changes.Add($"{side} {source.Id} Progress {target.Progress:0.##} -> {source.Progress:0.##}");
                target.Progress = source.Progress;
            }
        }
    }
}
