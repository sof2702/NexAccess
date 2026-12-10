-- NexAccess
-- 012: Identificadores UUID para sincronizacion offline
-- PostgreSQL

-- Eventos de acceso generados por terminales ESP32.
ALTER TABLE public.evento_acceso
ADD COLUMN IF NOT EXISTS offline_event_id UUID;

-- Marcaciones originadas por eventos offline.
ALTER TABLE public.marcacion
ADD COLUMN IF NOT EXISTS offline_event_id UUID;

-- Evitar duplicar eventos durante los reintentos.
CREATE UNIQUE INDEX IF NOT EXISTS
    uq_evento_acceso_offline_event_id
ON public.evento_acceso (offline_event_id);

-- Evitar duplicar marcaciones.
CREATE UNIQUE INDEX IF NOT EXISTS
    uq_marcacion_offline_event_id
ON public.marcacion (offline_event_id);
