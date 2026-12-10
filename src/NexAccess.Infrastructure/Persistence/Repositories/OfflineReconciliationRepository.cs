using Microsoft.EntityFrameworkCore;
using NexAccess.Application.Interfaces.Repositories;

namespace NexAccess.Infrastructure.Persistence.Repositories;

public sealed class OfflineReconciliationRepository
    : IOfflineReconciliationRepository
{
    private readonly NexAccessDbContext _context;

    public OfflineReconciliationRepository(
        NexAccessDbContext context)
    {
        _context = context;
    }

    public async Task<bool> ExistsAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var matches = await _context.Database
            .SqlQuery<Guid>(
                $"SELECT offline_event_id FROM public.conciliacion_offline WHERE offline_event_id = {eventId}")
            .ToListAsync(cancellationToken);

        return matches.Count > 0;
    }

    public async Task AddPendingAsync(
        Guid eventId,
        long accessEventId,
        long employeeId,
        DateTime occurredAtUtc,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO public.conciliacion_offline
                (offline_event_id, id_evento_acceso,
                 id_empleado, fecha_hora, estado, motivo)
               VALUES
                ({eventId}, {accessEventId},
                 {employeeId}, {occurredAtUtc},
                 'PENDIENTE', {reason})",
            cancellationToken);
    }
}
