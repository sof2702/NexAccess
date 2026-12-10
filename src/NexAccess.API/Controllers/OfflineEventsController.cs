using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NexAccess.API.Configuration;
using NexAccess.Application.DTOs.Access;
using NexAccess.Application.Exceptions;
using NexAccess.Application.Services;

namespace NexAccess.API.Controllers;

[ApiController]
[Route("api/v1/devices/{codigo}/offline-events")]
[Authorize(
    AuthenticationSchemes =
        DeviceKeyAuthenticationHandler.SchemeName)]
public class OfflineEventsController(
    OfflineEventSyncService syncService,
    IConfiguration configuration,
    ILogger<OfflineEventsController> logger
) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Sync(
        string codigo,
        [FromBody] OfflineEventSyncRequest request,
        CancellationToken cancellationToken)
    {
        var authenticatedDevice = User.GetDevice();

        // Verificar que la clave pertenece
        // al dispositivo indicado en la URL.
        if (!string.Equals(
            authenticatedDevice.Code,
            codigo,
            StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        // Habilitacion controlada.
        // Por defecto permanece deshabilitada.
        if (!configuration.GetValue<bool>(
            "OfflineSync:Enabled"))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new
                {
                    eventId = request?.EventId,
                    confirmed = false,
                    status = "OFFLINE_SYNC_DISABLED"
                });
        }

        try
        {
            var result = await syncService.ProcessAsync(
                request,
                authenticatedDevice.Id,
                authenticatedDevice.Code,
                cancellationToken);

            // Confirmar exclusivamente cuando
            // el procesamiento completo terminó.
            if (result.Confirmed)
            {
                return Ok(new
                {
                    eventId = result.EventId,
                    confirmed = true,
                    status = result.Status,
                    duplicate = result.Duplicate
                });
            }

            // UUID reutilizado o estado inconsistente.
            if (result.Status is
                "EVENT_ID_CONFLICT" or
                "INCONSISTENT_EVENT_STATE")
            {
                return Conflict(new
                {
                    eventId = result.EventId,
                    confirmed = false,
                    status = result.Status
                });
            }

            // Pendiente de conciliacion:
            // el ESP32 debe conservar el evento.
            if (result.Status is
                "ATTENDANCE_RECONCILIATION_REQUIRED" or
                "ATTENDANCE_DUPLICATE")
            {
                return StatusCode(
                    StatusCodes.Status409Conflict,
                    new
                    {
                        eventId = result.EventId,
                        confirmed = false,
                        status = result.Status
                    });
            }

            // Datos rechazados por validacion.
            return UnprocessableEntity(new
            {
                eventId = result.EventId,
                confirmed = false,
                status = result.Status
            });
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ConflictException ex)
        {
            logger.LogWarning(
                ex,
                "Conflicto de persistencia offline");

            return Conflict(new
            {
                eventId = request?.EventId,
                confirmed = false,
                status = "PERSISTENCE_CONFLICT"
            });
        }
        catch (PersistenceException ex)
        {
            // Incluye posibles conflictos de insercion.
            // Nunca confirmar una escritura fallida.
            logger.LogError(
                ex,
                "Error PostgreSQL sincronizando evento offline");

            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new
                {
                    eventId = request?.EventId,
                    confirmed = false,
                    status = "DATABASE_WRITE_FAILED"
                });
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Error sincronizando evento offline");

            return StatusCode(
                StatusCodes.Status500InternalServerError,
                new
                {
                    eventId = request?.EventId,
                    confirmed = false,
                    status = "OFFLINE_SYNC_ERROR"
                });
        }
    }
}
