/* ============================================================================
   EUROVIP - Excursiones: PARQUES TEMÁTICOS Y DE AVENTURA con tarifa para extranjero y tarifa local
   BASE: TropitoursVDT  |  ESQUEMA: Eurovip  |  Fecha: 08/12/2026
   Correr en el 10.10.10.29 ANTES de publicar BackEurovip, la API y la web. Se puede correr varias veces.
   No borra ni cambia ningún dato existente.

   EXPLICACION SENCILLA
   - Pedido: en Excursiones poder cargar parques (Ocean World, El Dorado Park, Bávaro Adventure…) con dos precios:
     tarifa para EXTRANJERO y tarifa LOCAL (residentes en RD). Solo esos parques; las demás excursiones no cambian.
   - servicio_excursion.es_parque   : 1 = es parque temático/de aventura (sale en la pestaña «Parques» del BackOffice). 0 por defecto.
   - servicio_excursion.precio_local: tarifa local por persona, en la MISMA moneda que el precio. NULL = no tiene tarifa local.
   - El precio de siempre (columna precio) pasa a ser, en los parques, la TARIFA PARA EXTRANJERO. Nada más cambia de significado.
   - spPortalListarExcursiones devuelve las dos columnas nuevas AL FINAL (la API vieja las ignora: no se rompe nada).
   ============================================================================ */
USE [TropitoursVDT];
GO

IF COL_LENGTH('Eurovip.servicio_excursion', 'es_parque') IS NULL
    ALTER TABLE Eurovip.servicio_excursion ADD es_parque bit NOT NULL
        CONSTRAINT DF_Eurovip_servicio_excursion_es_parque DEFAULT (0);
GO
IF COL_LENGTH('Eurovip.servicio_excursion', 'precio_local') IS NULL
    ALTER TABLE Eurovip.servicio_excursion ADD precio_local decimal(12,2) NULL
        CONSTRAINT CK_Eurovip_servicio_excursion_precio_local CHECK (precio_local IS NULL OR precio_local >= 0);
GO

/* spPortalListarExcursiones: igual que antes + es_parque y precio_local al final. */
CREATE OR ALTER PROCEDURE Eurovip.spPortalListarExcursiones
    @Destino varchar(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT e.id_Excursion AS id_excursion, LTRIM(RTRIM(e.id_destino)) AS destino, d.id_pais, e.nombre, e.descripcion,
           e.cancelable, CAST(e.precio AS decimal(19,4)) AS precio, e.id_moneda AS id_moneda, e.peso, CAST(e.precio_proveedor AS decimal(19,4)) AS precio_proveedor,
           '/imagenes/excursiones/' + Eurovip.fnNombreImagen(e.nombre) + '.webp' AS imagen,
           (SELECT TOP 1 v.ruta FROM Eurovip.vMultimedia v WHERE v.tipo = 'EXCURSION' AND v.id_excursion = e.id_Excursion AND v.uso = 'PORTADA') AS imagen_ruta,
           e.incluye, e.no_incluye, e.condiciones, e.documentacion, e.importante, e.oferta_especial,
           e.es_parque, CAST(e.precio_local AS decimal(19,4)) AS precio_local
      FROM Eurovip.servicio_excursion e
      OUTER APPLY (SELECT TOP 1 id_pais FROM Eurovip.destino x WHERE x.id_destino = LTRIM(RTRIM(e.id_destino)) AND x.id_idioma = 'ES') d
     WHERE @Destino IS NULL OR LTRIM(RTRIM(e.id_destino)) = LTRIM(RTRIM(@Destino))
     ORDER BY destino, CASE WHEN e.peso IS NULL THEN 1 ELSE 0 END, e.peso, CASE WHEN ISNULL(e.precio, 0) > 0 THEN 0 ELSE 1 END, e.precio, e.nombre;
END
GO

-- Comprobación
SELECT 'servicio_excursion.es_parque' AS revision, CASE WHEN COL_LENGTH('Eurovip.servicio_excursion','es_parque') > 0 THEN 'ok' ELSE 'FALTA' END AS estado
UNION ALL
SELECT 'servicio_excursion.precio_local', CASE WHEN COL_LENGTH('Eurovip.servicio_excursion','precio_local') > 0 THEN 'ok' ELSE 'FALTA' END;
GO
