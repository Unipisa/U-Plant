using Microsoft.EntityFrameworkCore;
using UPlant.Models.DB;

namespace UPlant.Services;

internal static class TreeInterventionChanges
{
    public static async Task ApplyAsync(Entities db, InterventiAlberi current, InterventiAlberi update,
        Guid user, DateTime date, CancellationToken token = default)
    {
        var wasClosed = current.statoIntervento;
        current.priorita = update.priorita;
        current.intervento = update.intervento;
        current.fornitore = update.fornitore;
        current.motivo = update.motivo;
        current.esitointervento = update.esitointervento;
        current.statoIntervento = update.statoIntervento;
        current.dataultimamodifica = date;
        if (user != Guid.Empty)
        {
            current.utenteultimamodifica = user;
        }

        if (current.statoIntervento)
        {
            current.statoIndividuo = update.statoIndividuo;
            current.condizione = update.condizione;
        }
        if (!wasClosed && !current.statoIntervento)
        {
            return;
        }

        var history = current.storicoIndividuoId is { } historyId
            ? await db.StoricoIndividuo.FirstOrDefaultAsync(row => row.id == historyId, token) : null;
        if (!current.statoIntervento)
        {
            if (history != null)
            {
                db.StoricoIndividuo.Remove(history);
            }
            current.storicoIndividuoId = null;
            return;
        }
        if (!wasClosed)
        {
            history = new StoricoIndividuo { id = Guid.NewGuid(), individuo = current.individuo };
            db.StoricoIndividuo.Add(history);
            current.storicoIndividuoId = history.id;
        }
        if (history != null)
        {
            history.statoIndividuo = current.statoIndividuo;
            history.condizione = current.condizione;
            history.operazioniColturali = current.esitointervento;
            history.utente = current.utenteultimamodifica != Guid.Empty ? current.utenteultimamodifica : current.utenteapertura;
            history.dataInserimento = date;
        }
    }
}
