using Microsoft.EntityFrameworkCore;
using UPlant.Models.DB;

namespace UPlant.Services;

internal static class RouteIndividuals
{
    internal enum AddResult { Added, AlreadyPresent, NotFound }

    internal static async Task<AddResult> AddAsync(Entities db, Guid routeId, Guid individualId, CancellationToken token)
    {
        // Keep the membership check and insert under the same lock for simultaneous scans and retries.
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO [dbo].[IndividuiPercorso] ([percorso], [individuo])
            SELECT p.[id], i.[id]
            FROM [dbo].[Percorsi] AS p
            CROSS JOIN [dbo].[Individui] AS i
            WHERE p.[id] = {routeId} AND i.[id] = {individualId}
            AND NOT EXISTS (
                SELECT 1 FROM [dbo].[IndividuiPercorso] WITH (UPDLOCK, HOLDLOCK)
                WHERE [percorso] = p.[id] AND [individuo] = i.[id]
            )
            """, token);
        if (inserted > 0) return AddResult.Added;

        var bothExist = await db.Percorsi.AnyAsync(route => route.id == routeId, token)
            && await db.Individui.AnyAsync(individual => individual.id == individualId, token);
        return bothExist ? AddResult.AlreadyPresent : AddResult.NotFound;
    }
}
