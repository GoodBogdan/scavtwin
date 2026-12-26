using System.Text.Json;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace SharedProgress;

// Read-only route the client plugin asks for the scav values currently in the profile
[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public class ScavStateRouter(JsonUtil jsonUtil, SaveServer saveServer, ProgressSync progressSync)
    : StaticRouter(
        jsonUtil,
        [
            new RouteAction(
                "/sharedprogress/scav",
                (url, info, sessionId, output, cancellationToken) => ValueTask.FromResult<object>(GetScavState(saveServer, progressSync, sessionId))
            ),
        ]
    )
{
    private static string GetScavState(SaveServer saveServer, ProgressSync progressSync, MongoId sessionId)
    {
        var scav =
            !sessionId.IsEmpty && saveServer.ProfileExists(sessionId)
                ? saveServer.GetProfile(sessionId).CharacterData?.ScavData
                : null;

        if (scav?.Info is null)
        {
            return "{}";
        }

        return JsonSerializer.Serialize(
            new
            {
                debugLogging = progressSync.DebugLogging,
                experience = scav.Info.Experience ?? 0,
                skills = (scav.Skills?.Common ?? []).GroupBy(s => s.Id).ToDictionary(g => g.Key.ToString(), g => g.First().Progress),
            }
        );
    }
}
