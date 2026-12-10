using Microsoft.Extensions.Options;
using NexAccess.Application.DTOs.Access;
using NexAccess.Application.Interfaces;
using NexAccess.Application.Interfaces.Repositories;
using NexAccess.Application.Options;
using NexAccess.Application.Validators;
using NexAccess.Domain.Entities;
using NexAccess.Domain.Enums;

namespace NexAccess.Application.Services;

public sealed record OfflineSyncResult(
    Guid EventId,
    bool Confirmed,
    string Status,
    bool Duplicate = false);

public class OfflineEventSyncService
{
    private static readonly TimeSpan FutureTolerance =
        TimeSpan.FromMinutes(5);

    private readonly IAccessEventRepository _accessEvents;
    private readonly IAttendanceRepository _attendance;
    private readonly IOfflineReconciliationRepository _reconciliations;
    private readonly ICredentialRepository _credentials;
    private readonly IDeviceRepository _devices;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly AttendanceService _attendanceService;
    private readonly AttendanceOptions _options;

    public OfflineEventSyncService(
        IAccessEventRepository accessEvents,
        IAttendanceRepository attendance,
        IOfflineReconciliationRepository reconciliations,
        ICredentialRepository credentials,
        IDeviceRepository devices,
        IUnitOfWork unitOfWork,
        IClock clock,
        AttendanceService attendanceService,
        IOptions<AttendanceOptions> options)
    {
        _accessEvents = accessEvents;
        _attendance = attendance;
        _reconciliations = reconciliations;
        _credentials = credentials;
        _devices = devices;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _attendanceService = attendanceService;
        _options = options.Value;
    }

    // ==========================================
    // 1. VALIDAR SOLICITUD
    // ==========================================

    public bool ValidateRequest(
        OfflineEventSyncRequest request,
        string authenticatedDeviceCode,
        DateTime utcNow,
        out string error)
    {
        error = string.Empty;

        if (request is null)
        {
            error = "INVALID_REQUEST";
            return false;
        }

        if (request.EventId == Guid.Empty)
        {
            error = "INVALID_EVENT_ID";
            return false;
        }

        if (string.IsNullOrWhiteSpace(authenticatedDeviceCode) ||
            !string.Equals(
                request.DeviceCode?.Trim(),
                authenticatedDeviceCode,
                StringComparison.OrdinalIgnoreCase))
        {
            error = "DEVICE_MISMATCH";
            return false;
        }

        if (string.IsNullOrWhiteSpace(request.CredentialCode) ||
            request.CredentialCode.Length > 150)
        {
            error = "INVALID_CREDENTIAL";
            return false;
        }

        if (request.OccurredAtUtc.Kind != DateTimeKind.Utc ||
            request.OccurredAtUtc == default ||
            request.OccurredAtUtc > utcNow + FutureTolerance)
        {
            error = "INVALID_OCCURRED_AT";
            return false;
        }

        if (request.Result is not
            ("AUTORIZADO" or "RECHAZADO"))
        {
            error = "INVALID_RESULT";
            return false;
        }

        if (string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Length > 100)
        {
            error = "INVALID_REASON";
            return false;
        }

        return true;
    }

    // ==========================================
    // 2. VALIDAR HISTORIAL DE CREDENCIAL
    // ==========================================

    private static bool CredentialWasValidAt(
        Credential credential,
        DateTime occurredAtUtc)
    {
        if (credential.Type != CredentialType.Fisica)
            return false;

        if (credential.IssuedAt > occurredAtUtc)
            return false;

        if (credential.ExpiresAt.HasValue &&
            credential.ExpiresAt.Value <= occurredAtUtc)
            return false;

        if (credential.RevokedAt.HasValue &&
            credential.RevokedAt.Value <= occurredAtUtc)
            return false;

        return true;
    }

    // ==========================================
    // 3. BUSCAR DISPOSITIVO Y CREDENCIAL
    // ==========================================

    private async Task<(
        Device? Device,
        Credential? Credential,
        string? Error)> ResolveEventEntitiesAsync(
        long authenticatedDeviceId,
        OfflineEventSyncRequest request,
        CancellationToken cancellationToken)
    {
        var device = await _devices.GetByIdAsync(
            authenticatedDeviceId,
            cancellationToken);

        if (device is null || !device.IsActive)
            return (null, null, "DEVICE_INACTIVE");

        if (!string.Equals(
            device.Code,
            request.DeviceCode,
            StringComparison.OrdinalIgnoreCase))
        {
            return (null, null, "DEVICE_MISMATCH");
        }

        Credential? credential = null;

        if (CredentialCode.TryNormalize(
            request.CredentialCode,
            out var normalizedCode))
        {
            credential = await _credentials.GetByCodeAsync(
                normalizedCode,
                cancellationToken);
        }

        // Una credencial desconocida puede producir
        // un evento RECHAZADO que debemos auditar.
        if (request.Result == "AUTORIZADO")
        {
            if (credential is null)
                return (device, null, "CREDENTIAL_NOT_FOUND");


        }

        return (device, credential, null);
    }

    // ==========================================
    // 4. CONSULTAR EVENTO YA PROCESADO
    // ==========================================

    public async Task<bool> IsAlreadyProcessedAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
            return false;

        var existing =
            await _accessEvents.GetByOfflineEventIdAsync(
                eventId,
                cancellationToken);

        return existing is not null;
    }

    // ==========================================
    // 5. VERIFICAR IDENTIDAD DE UN REINTENTO
    // ==========================================

    private static bool SameEvent(
        AccessEvent existing,
        OfflineEventSyncRequest request,
        long authenticatedDeviceId)
    {
        var expectedResult =
            request.Result == "AUTORIZADO"
                ? AccessResult.Autorizado
                : AccessResult.Rechazado;

        return
            existing.OfflineEventId == request.EventId &&
            existing.DeviceId == authenticatedDeviceId &&
            existing.OccurredAt == request.OccurredAtUtc &&
            existing.Result == expectedResult &&
            existing.PresentedCode == request.CredentialCode &&
            existing.Reason == request.Reason;
    }

    // ==========================================
    // 6. CONSTRUIR EVENTO DE ACCESO
    // ==========================================

    private static AccessEvent BuildOfflineAccessEvent(
        OfflineEventSyncRequest request,
        Device device,
        Credential? credential,
        DateTime receivedAtUtc)
    {
        return new AccessEvent
        {
            OfflineEventId = request.EventId,

            DeviceId = device.Id,
            AreaId = device.AreaId,

            EmployeeId = credential?.EmployeeId,
            CredentialId = credential?.Id,

            PresentedCode = request.CredentialCode,

            OccurredAt = request.OccurredAtUtc,
            CreatedAt = receivedAtUtc,

            Result = request.Result == "AUTORIZADO"
                ? AccessResult.Autorizado
                : AccessResult.Rechazado,

            Reason = request.Reason
        };
    }

    // ==========================================
    // 7. CALCULAR TIPO DE MARCACION
    // ==========================================

    private async Task<AttendanceType>
        CalculateOfflineAttendanceTypeAsync(
        long employeeId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var previous =
            await _attendance.GetLastBeforeAsync(
                employeeId,
                occurredAtUtc,
                cancellationToken);

        return _attendanceService.NextType(
            previous,
            occurredAtUtc);
    }

    // ==========================================
    // 8. DETECTAR DESORDEN CRONOLOGICO
    // ==========================================

    private async Task<bool>
        RequiresAttendanceReconciliationAsync(
        long employeeId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var next = await _attendance.GetFirstAfterAsync(
            employeeId,
            occurredAtUtc,
            cancellationToken);

        return next is not null;
    }

    // ==========================================
    // 9. VALIDAR MARCACION
    // ==========================================

    private async Task<string?> ValidateOfflineAttendanceAsync(
        OfflineEventSyncRequest request,
        Device device,
        Credential credential,
        CancellationToken cancellationToken)
    {
        if (!device.RegistersAttendance ||
            request.Result != "AUTORIZADO")
        {
            return "ATTENDANCE_NOT_REQUIRED";
        }

        var existing =
            await _attendance.GetByOfflineEventIdAsync(
                request.EventId,
                cancellationToken);

        if (existing is not null)
            return "ATTENDANCE_ALREADY_EXISTS";

        var duplicateWindow = TimeSpan.FromSeconds(
            Math.Max(0, _options.DuplicateWindowSeconds));

        bool duplicate = await _attendance.ExistsNearAsync(
            credential.EmployeeId,
            request.OccurredAtUtc,
            duplicateWindow,
            cancellationToken);

        if (duplicate)
            return "ATTENDANCE_DUPLICATE";

        bool reconciliation =
            await RequiresAttendanceReconciliationAsync(
                credential.EmployeeId,
                request.OccurredAtUtc,
                cancellationToken);

        if (reconciliation)
            return "ATTENDANCE_RECONCILIATION_REQUIRED";

        return null;
    }

    // ==========================================
    // 10. CONSTRUIR MARCACION
    // ==========================================

    private async Task<AttendanceRecord>
        BuildOfflineAttendanceAsync(
        OfflineEventSyncRequest request,
        Device device,
        Credential credential,
        CancellationToken cancellationToken)
    {
        var type =
            await CalculateOfflineAttendanceTypeAsync(
                credential.EmployeeId,
                request.OccurredAtUtc,
                cancellationToken);

        return new AttendanceRecord
        {
            OfflineEventId = request.EventId,

            EmployeeId = credential.EmployeeId,
            CredentialId = credential.Id,
            DeviceId = device.Id,

            Type = type,
            OccurredAt = request.OccurredAtUtc,

            Source = AttendanceSource.Dispositivo,
            Note = "Sincronizacion offline",

            CreatedAt = _clock.UtcNow
        };
    }

    // ==========================================
    // 11. PROCESAR EVENTO OFFLINE
    // ==========================================

    public Task<OfflineSyncResult> ProcessAsync(
        OfflineEventSyncRequest request,
        long authenticatedDeviceId,
        string authenticatedDeviceCode,
        CancellationToken cancellationToken = default)
    {
        return _unitOfWork.ExecuteSerializableAsync(
            () => ProcessCoreAsync(
                request,
                authenticatedDeviceId,
                authenticatedDeviceCode,
                cancellationToken),
            cancellationToken);
    }

    private async Task<OfflineSyncResult> ProcessCoreAsync(
        OfflineEventSyncRequest request,
        long authenticatedDeviceId,
        string authenticatedDeviceCode,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        if (!ValidateRequest(
            request,
            authenticatedDeviceCode,
            now,
            out var error))
        {
            return new OfflineSyncResult(
                request?.EventId ?? Guid.Empty,
                false,
                error);
        }

        var (device, credential, resolutionError) =
            await ResolveEventEntitiesAsync(
                authenticatedDeviceId,
                request,
                cancellationToken);

        if (resolutionError is not null || device is null)
        {
            return new OfflineSyncResult(
                request.EventId,
                false,
                resolutionError ?? "DEVICE_NOT_FOUND");
        }

        // Comprobar si PostgreSQL ya tiene el UUID.
        var existing =
            await _accessEvents.GetByOfflineEventIdAsync(
                request.EventId,
                cancellationToken);

        if (existing is not null)
        {
            // No confirmar un UUID reutilizado con
            // dispositivo o contenido diferente.
            if (!SameEvent(
                existing,
                request,
                authenticatedDeviceId))
            {
                return new OfflineSyncResult(
                    request.EventId,
                    false,
                    "EVENT_ID_CONFLICT");
            }

            if (await _reconciliations.ExistsAsync(
                request.EventId,
                cancellationToken))
            {
                return new OfflineSyncResult(
                    request.EventId,
                    true,
                    "STORED_PENDING_RECONCILIATION",
                    true);
            }

            // Verificar que existe la marcacion correspondiente.
            if (request.Result == "AUTORIZADO" && device.RegistersAttendance)
            {
                var existingAttendance =
                    await _attendance.GetByOfflineEventIdAsync(
                        request.EventId,
                        cancellationToken);

                if (existingAttendance is null)
                {
                    return new OfflineSyncResult(
                        request.EventId,
                        false,
                        "INCONSISTENT_EVENT_STATE");
                }
            }
            return new OfflineSyncResult(
                request.EventId,
                true,
                "ALREADY_PROCESSED",
                true);
        }

        // Solo validar el historial de la credencial
        // para eventos nuevos. Los UUID existentes
        // ya fueron persistidos anteriormente.
        if (request.Result == "AUTORIZADO" &&
            credential is not null &&
            !CredentialWasValidAt(
                credential,
                request.OccurredAtUtc))
        {
            return new OfflineSyncResult(
                request.EventId,
                false,
                "CREDENTIAL_INVALID_AT_EVENT_TIME");
        }

        bool requiresAttendance =
            request.Result == "AUTORIZADO" &&
            device.RegistersAttendance;

        string? attendanceStatus = null;

        if (requiresAttendance)
        {
            if (credential is null)
            {
                return new OfflineSyncResult(
                    request.EventId,
                    false,
                    "CREDENTIAL_NOT_FOUND");
            }

            attendanceStatus =
                await ValidateOfflineAttendanceAsync(
                    request,
                    device,
                    credential,
                    cancellationToken);

            // No confirmar eventos que requieren
            // conciliación cronológica.
            if (attendanceStatus ==
                "ATTENDANCE_ALREADY_EXISTS")
            {
                return new OfflineSyncResult(
                    request.EventId,
                    false,
                    "INCONSISTENT_EVENT_STATE");
            }
        }

        // Construir el evento de acceso.
        var accessEvent = BuildOfflineAccessEvent(
            request,
            device,
            credential,
            now);

        _accessEvents.Add(accessEvent);

        if (attendanceStatus is
            "ATTENDANCE_DUPLICATE" or
            "ATTENDANCE_RECONCILIATION_REQUIRED")
        {
            // Obtener el ID de evento_acceso sin
            // confirmar todavia la transaccion.
            await _unitOfWork.SaveChangesAsync(
                cancellationToken);

            await _reconciliations.AddPendingAsync(
                request.EventId,
                accessEvent.Id,
                credential!.EmployeeId,
                request.OccurredAtUtc,
                attendanceStatus,
                cancellationToken);

            // El commit ocurre en ExecuteSerializableAsync.
            return new OfflineSyncResult(
                request.EventId,
                true,
                "STORED_PENDING_RECONCILIATION");
        }

        // Crear marcación solo cuando corresponda
        // y no exista una duplicada por intervalo.
        if (requiresAttendance &&
            attendanceStatus is null)
        {
            var attendanceRecord =
                await BuildOfflineAttendanceAsync(
                    request,
                    device,
                    credential!,
                    cancellationToken);

            _attendance.Add(attendanceRecord);
        }

        // EF Core persiste las inserciones pendientes
        // mediante una única operación SaveChanges.
        // Si falla, no devolver confirmación al ESP32.
        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return new OfflineSyncResult(
            request.EventId,
            true,
            "SYNCED");
    }
}
