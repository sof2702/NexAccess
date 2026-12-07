
BEGIN;

-- ==========================================
-- EMPLEADOS
-- ==========================================

CREATE TRIGGER trg_empleado_version_insert
AFTER INSERT ON empleado
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_empleado_version_delete
AFTER DELETE ON empleado
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_empleado_version_update
AFTER UPDATE ON empleado
FOR EACH ROW
WHEN (
    OLD.activo IS DISTINCT FROM NEW.activo
)
EXECUTE FUNCTION incrementar_version_permisos();


-- ==========================================
-- ROLES
-- ==========================================

CREATE TRIGGER trg_rol_version_insert
AFTER INSERT ON rol
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_rol_version_delete
AFTER DELETE ON rol
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_rol_version_update
AFTER UPDATE ON rol
FOR EACH ROW
WHEN (
    OLD.activo IS DISTINCT FROM NEW.activo
)
EXECUTE FUNCTION incrementar_version_permisos();


-- ==========================================
-- ASIGNACION DE ROLES A EMPLEADOS
-- ==========================================

CREATE TRIGGER trg_empleado_rol_version_insert
AFTER INSERT ON empleado_rol
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_empleado_rol_version_delete
AFTER DELETE ON empleado_rol
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();


-- ==========================================
-- AREAS
-- ==========================================

CREATE TRIGGER trg_area_version_insert
AFTER INSERT ON area
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_area_version_delete
AFTER DELETE ON area
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_area_version_update
AFTER UPDATE ON area
FOR EACH ROW
WHEN (
    OLD.activo IS DISTINCT FROM NEW.activo
    OR OLD.restringida IS DISTINCT FROM NEW.restringida
)
EXECUTE FUNCTION incrementar_version_permisos();


-- ==========================================
-- PERMISOS DE ACCESO
-- ==========================================

CREATE TRIGGER trg_permiso_version_insert
AFTER INSERT ON permiso_acceso
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_permiso_version_delete
AFTER DELETE ON permiso_acceso
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

CREATE TRIGGER trg_permiso_version_update
AFTER UPDATE ON permiso_acceso
FOR EACH ROW
WHEN (
    OLD.id_rol IS DISTINCT FROM NEW.id_rol
    OR OLD.id_area IS DISTINCT FROM NEW.id_area
    OR OLD.activo IS DISTINCT FROM NEW.activo
    OR OLD.hora_desde IS DISTINCT FROM NEW.hora_desde
    OR OLD.hora_hasta IS DISTINCT FROM NEW.hora_hasta
    OR OLD.lunes IS DISTINCT FROM NEW.lunes
    OR OLD.martes IS DISTINCT FROM NEW.martes
    OR OLD.miercoles IS DISTINCT FROM NEW.miercoles
    OR OLD.jueves IS DISTINCT FROM NEW.jueves
    OR OLD.viernes IS DISTINCT FROM NEW.viernes
    OR OLD.sabado IS DISTINCT FROM NEW.sabado
    OR OLD.domingo IS DISTINCT FROM NEW.domingo
)
EXECUTE FUNCTION incrementar_version_permisos();

COMMIT;
