using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NexAccess.API.Configuration;
using NexAccess.Domain.Enums;
using NexAccess.Infrastructure.Persistence;
using System.Data;

namespace NexAccess.API.Controllers;

[ApiController]
[Route("api/v1/devices/{codigo}/offline-permissions")]
[Authorize(AuthenticationSchemes = DeviceKeyAuthenticationHandler.SchemeName)]
public class OfflinePermissionsController(
    NexAccessDbContext db) : ControllerBase
{

    // ==========================================
    // CONSULTAR VERSION DE PERMISOS
    // ==========================================

    [HttpGet("version")]
    public async Task<IActionResult> GetVersion(
        string codigo,
        CancellationToken cancellationToken)
    {
        var authenticatedDevice = User.GetDevice();

        // La clave solamente puede consultar
        // la version de su propio dispositivo.
        if (!string.Equals(
                authenticatedDevice.Code,
                codigo,
                StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        // Verificar que el dispositivo siga activo.
        var deviceActive = await db.Devices
            .AsNoTracking()
            .AnyAsync(
                d => d.Id == authenticatedDevice.Id &&
                     d.IsActive,
                cancellationToken);

        if (!deviceActive)
        {
            return Unauthorized();
        }

        // Consultar la version actual.
        var version = await db.Database
            .SqlQueryRaw<long>(
                "SELECT version AS \"Value\" FROM version_permisos WHERE id = 1")
            .SingleAsync(cancellationToken);

        return Ok(new
        {
            PermissionsVersion = version
        });
    }



    [HttpGet]
    public async Task<IActionResult> Get(
        string codigo,
        CancellationToken cancellationToken)
    {
	// Mantener una fotografia consistente de permisos
	// durante toda la generacion del snapshot.
	await using var transaction =
            await db.Database.BeginTransactionAsync(
                IsolationLevel.RepeatableRead,
                cancellationToken);

        var authenticatedDevice = User.GetDevice();

        // La clave solamente puede consultar su propio dispositivo.
        if (!string.Equals(
                authenticatedDevice.Code,
                codigo,
                StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        var device = await db.Devices
            .AsNoTracking()
            .Include(d => d.Area)
            .FirstOrDefaultAsync(
                d => d.Id == authenticatedDevice.Id,
                cancellationToken);

        if (device is null || !device.IsActive)
            return Unauthorized();

        var now = DateTime.UtcNow;

         // Obtener la version correspondiente al snapshot.
        // Todas las consultas de esta transaccion utilizaran
        // la misma fotografia de PostgreSQL.
        var permissionsVersion = await db.Database
            .SqlQueryRaw<long>(
                "SELECT version AS \"Value\" FROM version_permisos WHERE id = 1")
            .SingleAsync(cancellationToken);


        // Por ahora, solamente credenciales fisicas.
        var credentials = await db.Credentials
            .AsNoTracking()
            .Include(c => c.Employee)
            .Where(c =>
                c.Type == CredentialType.Fisica &&
                c.IsActive &&
                c.RevokedAt == null &&
                (c.ExpiresAt == null || c.ExpiresAt > now) &&
                c.Employee != null &&
                c.Employee.IsActive)
            .ToListAsync(cancellationToken);

        // Cargar roles activos de los empleados involucrados.
        var employeeIds = credentials
            .Select(c => c.EmployeeId)
            .Distinct()
            .ToArray();

        var employeeRoles = await (
            from er in db.EmployeeRoles.AsNoTracking()
            join role in db.Roles.AsNoTracking()
                on er.RoleId equals role.Id
            where employeeIds.Contains(er.EmployeeId)
                  && role.IsActive
            select new
            {
                er.EmployeeId,
                er.RoleId
            })
            .ToListAsync(cancellationToken);

        // Permisos activos correspondientes al area del dispositivo.
        var permissions = device.AreaId.HasValue
            ? await db.AccessPermissions
                .AsNoTracking()
                .Where(p =>
                    p.AreaId == device.AreaId.Value &&
                    p.IsActive)
                .ToListAsync(cancellationToken)
            : new List<NexAccess.Domain.Entities.AccessPermission>();

        var activeRoleIds = employeeRoles
            .Select(r => r.RoleId)
            .ToHashSet();

        permissions = permissions
            .Where(p => activeRoleIds.Contains(p.RoleId))
            .ToList();

        bool areaAvailable =
            device.Area is { IsActive: true };

        bool restricted =
            device.Area?.IsRestricted ?? true;

        // No entregar permisos de apertura cuando el area
        // del dispositivo no existe o esta desactivada.
        bool canExport =
            !device.ControlsAccess || areaAvailable;

        var exported = credentials
            .Select(c =>
            {
                var roleIds = employeeRoles
                    .Where(r => r.EmployeeId == c.EmployeeId)
                    .Select(r => r.RoleId)
                    .ToHashSet();

                var allowedSchedules = permissions
                    .Where(p => roleIds.Contains(p.RoleId))
                    .Select(p => new
                    {
                        p.Id,
                        p.Monday,
                        p.Tuesday,
                        p.Wednesday,
                        p.Thursday,
                        p.Friday,
                        p.Saturday,
                        p.Sunday,
                        p.StartTime,
                        p.EndTime
                    })
                    .ToArray();

                return new
                {
                    CredentialCode = c.CredentialCode,
                    EmployeeId = c.EmployeeId,
                    EmployeeName = c.Employee!.FullName,
                    ExpiresAtUtc = c.ExpiresAt,
                    Schedules = allowedSchedules
                };
            })
            .Where(c =>
                canExport &&
                (!device.ControlsAccess ||
                 !restricted ||
                 c.Schedules.Length > 0))
            .ToArray();

        // Finalizar la transaccion de lectura consistente.
        await transaction.CommitAsync(cancellationToken);

        return Ok(new
        {
            SchemaVersion = 1,
            PermissionsVersion = permissionsVersion,
            DeviceCode = device.Code,
            GeneratedAtUtc = now,
            ExpiresAtUtc = now.AddHours(24),
            AreaId = device.AreaId,
            AreaActive = areaAvailable,
            AreaRestricted = restricted,
            ControlsAccess = device.ControlsAccess,
            RegistersAttendance = device.RegistersAttendance,
            Credentials = exported
        });
    }
}
