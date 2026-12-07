
BEGIN;

-- Incrementar la version global de permisos.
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

-- Nuevas credenciales.
CREATE TRIGGER trg_credencial_version_insert
AFTER INSERT ON credencial
FOR EACH STATEMENT
EXECUTE FUNCTION incrementar_version_permisos();

-- Credenciales eliminadas.
CREATE TRIGGER trg_credencial_version_delete
AFTER DELETE ON credencial
FOR EACH STATEMENT
EXECUTE FUNCTION incrementar_version_permisos();

-- Cambios relevantes para el acceso offline.
CREATE TRIGGER trg_credencial_version_update
AFTER UPDATE OF
    codigo_credencial,
    id_empleado,
    tipo,
    activa,
    fecha_expiracion,
    revocada_at
ON credencial
FOR EACH STATEMENT
EXECUTE FUNCTION incrementar_version_permisos();

COMMIT;
