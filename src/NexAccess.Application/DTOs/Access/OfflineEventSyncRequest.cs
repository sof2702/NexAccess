namespace NexAccess.Application.DTOs.Access;

public sealed class OfflineEventSyncRequest
{
    public Guid EventId { get; set; }

    public string DeviceCode { get; set; } = string.Empty;

    public string CredentialCode { get; set; } = string.Empty;

    public DateTime OccurredAtUtc { get; set; }

    public string Result { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;
}
