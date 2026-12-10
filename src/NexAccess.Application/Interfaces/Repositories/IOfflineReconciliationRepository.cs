namespace NexAccess.Application.Interfaces.Repositories;

public interface IOfflineReconciliationRepository
{
    Task<bool> ExistsAsync(
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task AddPendingAsync(
        Guid eventId,
        long accessEventId,
        long employeeId,
        DateTime occurredAtUtc,
        string reason,
        CancellationToken cancellationToken = default);
}
