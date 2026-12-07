
BEGIN;

-- Version global de los permisos offline.
-- Se incrementara cuando cambien credenciales,
-- empleados, roles, areas o permisos de acceso.

CREATE TABLE IF NOT EXISTS version_permisos (
    id SMALLINT PRIMARY KEY
       CHECK (id = 1),

    version BIGINT NOT NULL DEFAULT 1
       CHECK (version >= 1),

    actualizado_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Crear la version inicial sin modificar
-- una version existente.
INSERT INTO version_permisos (
    id,
    version,
    actualizado_at
)
VALUES (
    1,
    1,
    NOW()
)
ON CONFLICT (id) DO NOTHING;

COMMIT;
