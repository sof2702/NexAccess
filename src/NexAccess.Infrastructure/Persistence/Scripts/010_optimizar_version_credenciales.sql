
BEGIN;

-- Eliminar los triggers anteriores.
DROP TRIGGER IF EXISTS
    trg_credencial_version_insert ON credencial;

DROP TRIGGER IF EXISTS
    trg_credencial_version_update ON credencial;

DROP TRIGGER IF EXISTS
    trg_credencial_version_delete ON credencial;

-- Funcion para incrementar la version.
CREATE OR REPLACE FUNCTION incrementar_version_permisos()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    UPDATE version_permisos
    SET version = version + 1,
        actualizado_at = NOW()
    WHERE id = 1;

    RETURN NULL;
END;
$$;

-- Nueva credencial.
CREATE TRIGGER trg_credencial_version_insert
AFTER INSERT ON credencial
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

-- Credencial eliminada.
CREATE TRIGGER trg_credencial_version_delete
AFTER DELETE ON credencial
FOR EACH ROW
EXECUTE FUNCTION incrementar_version_permisos();

-- Solo incrementar si cambian campos relevantes.
CREATE TRIGGER trg_credencial_version_update
AFTER UPDATE ON credencial
FOR EACH ROW
WHEN (
    OLD.codigo_credencial IS DISTINCT FROM NEW.codigo_credencial
    OR OLD.id_empleado IS DISTINCT FROM NEW.id_empleado
    OR OLD.tipo IS DISTINCT FROM NEW.tipo
    OR OLD.activa IS DISTINCT FROM NEW.activa
    OR OLD.fecha_expiracion IS DISTINCT FROM NEW.fecha_expiracion
    OR OLD.revocada_at IS DISTINCT FROM NEW.revocada_at
)
EXECUTE FUNCTION incrementar_version_permisos();

COMMIT;
