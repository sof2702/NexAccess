BEGIN;

CREATE TABLE IF NOT EXISTS public.conciliacion_offline (
    id BIGSERIAL PRIMARY KEY,

    offline_event_id UUID NOT NULL UNIQUE,

    id_evento_acceso BIGINT NOT NULL
        REFERENCES public.evento_acceso(id),

    id_empleado BIGINT NOT NULL
        REFERENCES public.empleado(id),

    fecha_hora TIMESTAMPTZ NOT NULL,

    estado VARCHAR(20) NOT NULL
        DEFAULT 'PENDIENTE',

    motivo VARCHAR(100) NOT NULL,

    observacion TEXT,

    created_at TIMESTAMPTZ NOT NULL
        DEFAULT NOW(),

    resolved_at TIMESTAMPTZ,

    CONSTRAINT chk_conciliacion_estado
        CHECK (
            estado IN (
                'PENDIENTE',
                'RESUELTO',
                'DESCARTADO'
            )
        ),

    CONSTRAINT chk_conciliacion_resolucion
        CHECK (
            (estado = 'PENDIENTE' AND resolved_at IS NULL)
            OR
            (estado <> 'PENDIENTE' AND resolved_at IS NOT NULL)
        )
);

CREATE UNIQUE INDEX IF NOT EXISTS
    uq_conciliacion_offline_evento_acceso
ON public.conciliacion_offline(id_evento_acceso);

CREATE INDEX IF NOT EXISTS
    ix_conciliacion_offline_pendientes
ON public.conciliacion_offline(
    id_empleado,
    fecha_hora
)
WHERE estado = 'PENDIENTE';

COMMIT;
