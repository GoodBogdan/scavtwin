using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace SharedProgress;

// Same URLs as the server's own routes, with a higher priority so these run after them
[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public class SyncRouter(JsonUtil jsonUtil, ProgressSync progressSync)
    : StaticRouter(
        jsonUtil,
        [
            // Profile selected
            new RouteAction(
                "/client/game/profile/select",
                async (url, info, sessionId, output, cancellationToken) =>
                {
                    await progressSync.SyncAsync(sessionId, cancellationToken);
                    return output!;
                }
            ),
            // Raid ended
            new RouteAction(
                "/client/match/local/end",
                async (url, info, sessionId, output, cancellationToken) =>
                {
                    await progressSync.SyncAsync(sessionId, cancellationToken);
                    return output!;
                }
            ),
            // Quest completed. This URL also carries item moves, trades and so on, so check the action
            new RouteAction(
                "/client/game/profile/items/moving",
                async (url, info, sessionId, output, cancellationToken) =>
                {
                    if (IsQuestCompletion(info))
                    {
                        await progressSync.SyncAsync(sessionId, cancellationToken);
                    }

                    return output!;
                },
                typeof(ItemEventRouterRequest)
            ),
        ]
    )
{
    private static bool IsQuestCompletion(IRequestData request)
    {
        return request is ItemEventRouterRequest { Data: { } events }
            && events.Any(e => e.TryGetProperty("Action", out var action) && action.GetString() == ItemEventActions.QUEST_COMPLETE);
    }
}
