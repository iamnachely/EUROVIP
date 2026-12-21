/* =============================================================================
   CAMBIO 151 · MULTIWEB HOTELES: «¿Para qué web es?» también en los hoteles de la vitrina (21/12/2026)
   -----------------------------------------------------------------------------
   Base de datos: TropitoursVDT2 (desarrollo). Rama de BackEurovip: feature/multiweb-cargas.
   Requisito: el script MULTIWEB_CARGAS_TropitoursVDT2_16DIC2026.sql (CAMBIO 149) ya corrido.
   Se puede correr varias veces (idempotente). NO borra ni cambia ningún dato existente.

   En palabras sencillas:
   Hoy los hoteles de BackOffice → Hoteles (la vitrina de la Home, Eurovip.inicio con tipo_servicio = 'HOTEL') no dicen
   para qué web son: salen en todas. Con este script cada hotel puede elegir sus webs, igual que ofertas, circuitos,
   excursiones, traslados y cruceros:
   1) Eurovip.tipo_carga  → se añade el tipo HOT (hoteles de la vitrina). Sus webs se guardan en Eurovip.carga_destino,
                            la misma tabla de siempre (no hay tablas nuevas).
   2) Eurovip.spCargaDestinoGuardar → acepta HOT (comprueba que el hotel exista en Eurovip.inicio). El resto queda igual.
   Hoteles sin web elegida = la ven todas las webs (como hoy). Si BackEurovip se publica sin este script, los hoteles
   se siguen guardando «para todas las webs» y en su editor sale el aviso de que falta este script.

   Para quitarlo (solo si se descarta la rama):
     DELETE FROM Eurovip.carga_destino WHERE tipo_carga = 'HOT'; DELETE FROM Eurovip.tipo_carga WHERE codigo = 'HOT';
     y volver a crear spCargaDestinoGuardar sin la línea de HOT.
   ============================================================================= */
SET XACT_ABORT ON;
GO

IF OBJECT_ID('Eurovip.carga_destino', 'U') IS NULL OR OBJECT_ID('Eurovip.tipo_carga', 'U') IS NULL
    THROW 50549, N'Falta Eurovip.carga_destino / Eurovip.tipo_carga (SPEC-054 y CAMBIO 149). Corre primero esos scripts.', 1;
GO

-- 1) Tipo de carga HOT ----------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM Eurovip.tipo_carga WHERE codigo = 'HOT')
    INSERT INTO Eurovip.tipo_carga (codigo, nombre, tabla, columna_id)
    VALUES ('HOT', N'Hoteles de la vitrina (Home)', N'Eurovip.inicio', N'id_servicio');
GO

-- 2) spCargaDestinoGuardar: igual que antes + HOT ---------------------------------
/* SPEC-054 · 14/12/2026 · CAMBIO 151 (21/12/2026): también HOT (hoteles de la vitrina, Eurovip.inicio).
   BackEurovip, bloque «¿Para qué web es?» y columnas «Mercados», «Webs», «Excluir» del Excel: REEMPLAZA los destinos de una carga.
     @TipoCarga: SRV (circuitos, ofertas, paquetes, combinados), EXC, TRA, CRU o HOT (Eurovip.tipo_carga).
     @Mercados / @Webs: códigos (ES,DO…) o IDWeb separados por comas que SÍ la ven (incluir).
     @ExcluirMercados / @ExcluirWebs: los que NO la ven aunque estén incluidos (gana el IDWeb sobre el mercado).
     Todo vacío = «Todos» (se borran sus destinos).
   Lo que no se puede leer (mercado que no está en Eurovip.mercado, IDWeb que no es un número) no se guarda y se
   devuelve en no_leidos: nunca se deja nada fuera en silencio. Un mismo destino incluido y excluido es un error. */
CREATE OR ALTER PROCEDURE Eurovip.spCargaDestinoGuardar
    @TipoCarga       char(3),
    @IdCarga         int,
    @Mercados        varchar(max) = NULL,
    @Webs            varchar(max) = NULL,
    @ExcluirMercados varchar(max) = NULL,
    @ExcluirWebs     varchar(max) = NULL,
    @Usuario         varchar(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (SELECT 1 FROM Eurovip.tipo_carga WHERE codigo = @TipoCarga)
        THROW 50542, N'Tipo de carga no válido: usa SRV, EXC, TRA, CRU o HOT.', 1;
    IF NOT (   (@TipoCarga = 'SRV' AND EXISTS (SELECT 1 FROM Eurovip.servicio           WHERE id_servicio  = @IdCarga))
            OR (@TipoCarga = 'EXC' AND EXISTS (SELECT 1 FROM Eurovip.servicio_excursion WHERE id_Excursion = @IdCarga))
            OR (@TipoCarga = 'TRA' AND EXISTS (SELECT 1 FROM Eurovip.traslado           WHERE id_traslado  = @IdCarga))
            OR (@TipoCarga = 'CRU' AND EXISTS (SELECT 1 FROM Eurovip.crucero            WHERE id_crucero   = @IdCarga))
            OR (@TipoCarga = 'HOT' AND EXISTS (SELECT 1 FROM Eurovip.inicio             WHERE id_servicio  = @IdCarga AND tipo_servicio = 'HOTEL')))
        THROW 50543, N'La carga no existe.', 1;

    DECLARE @leido TABLE (valor varchar(50), excluir bit, es_web bit);
    INSERT INTO @leido (valor, excluir, es_web)
    SELECT DISTINCT UPPER(LTRIM(RTRIM(v.value))), x.excluir, x.es_web
      FROM (VALUES (@Mercados, 0, 0), (@ExcluirMercados, 1, 0), (@Webs, 0, 1), (@ExcluirWebs, 1, 1)) x (lista, excluir, es_web)
     CROSS APPLY STRING_SPLIT(ISNULL(x.lista, ''), ',') v
     WHERE LTRIM(RTRIM(v.value)) <> '';

    DECLARE @nuevo TABLE (mercado char(2) NULL, id_web int NULL, excluir bit);
    INSERT INTO @nuevo (mercado, id_web, excluir)
    SELECT m.codigo, NULL, l.excluir FROM @leido l JOIN Eurovip.mercado m ON m.codigo = l.valor WHERE l.es_web = 0
    UNION   -- sin ALL: «0341» y «341» son la misma web
    SELECT NULL, TRY_CAST(l.valor AS int), l.excluir FROM @leido l WHERE l.es_web = 1 AND TRY_CAST(l.valor AS int) > 0;

    IF EXISTS (SELECT 1 FROM @nuevo GROUP BY mercado, id_web HAVING COUNT(*) > 1)
        THROW 50544, N'Un mismo mercado o web no puede estar incluido y excluido a la vez.', 1;

    BEGIN TRAN;
    DELETE FROM Eurovip.carga_destino WHERE tipo_carga = @TipoCarga AND id_carga = @IdCarga;
    INSERT INTO Eurovip.carga_destino (tipo_carga, id_carga, mercado, id_web, excluir, usuario_alta)
    SELECT @TipoCarga, @IdCarga, mercado, id_web, excluir, @Usuario FROM @nuevo;
    COMMIT;

    SELECT (SELECT COUNT(*) FROM @nuevo) AS destinos_guardados,
           (SELECT STRING_AGG(l.valor, ',') FROM @leido l
             WHERE (l.es_web = 0 AND NOT EXISTS (SELECT 1 FROM Eurovip.mercado m WHERE m.codigo = l.valor))
                OR (l.es_web = 1 AND ISNULL(TRY_CAST(l.valor AS int), 0) <= 0)) AS no_leidos;
END
GO

-- 3) Comprobación (solo lee) -------------------------------------------------------
SELECT codigo, nombre, tabla, columna_id FROM Eurovip.tipo_carga ORDER BY codigo;   -- debe salir HOT
SELECT COUNT(*) AS hoteles_vitrina FROM Eurovip.inicio WHERE tipo_servicio = 'HOTEL';
GO
