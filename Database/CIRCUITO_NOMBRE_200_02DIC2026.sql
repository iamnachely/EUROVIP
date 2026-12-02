/* ============================================================================
   EUROVIP - Circuitos: el NOMBRE del circuito pasa de 50 a 200 caracteres
   BASE: TropitoursVDT  |  ESQUEMA: Eurovip  |  Fecha: 02/12/2026
   Correr en el 10.10.10.29 ANTES de publicar BackEurovip. Se puede correr varias veces. No borra ni cambia datos.

   EXPLICACION SENCILLA
   - El nombre del circuito es la «llave» que une el circuito con sus destinos, itinerario, hoteles y salidas. Por eso no basta
     con cambiar una columna: hay que ampliarlo en todas las tablas donde aparece y, mientras tanto, quitar y volver a poner las
     relaciones (llaves foráneas) y dos reglas de la tabla multimedia. Todo queda igual que antes, solo que admite hasta 200.
   - Es solo AMPLIAR (50 -> 200): los nombres que hay hoy no cambian y las relaciones se recrean con la misma definición.
   - Se usa 200 y no 500 porque la tabla de prioridad por país (circuito_destino_prioridad.codigo) guarda el nombre en nvarchar(200).
   - Todo va en una sola transacción: si algo falla, no se cambia nada.
   ============================================================================ */
USE [TropitoursVDT];
GO
SET XACT_ABORT ON;
BEGIN TRAN;

-- 1) Guardar y quitar las llaves foráneas que usan nombre_circuito (se recrean más abajo, idénticas)
IF OBJECT_ID('tempdb..#fk') IS NOT NULL DROP TABLE #fk;
SELECT fk.name AS fk_name,
       QUOTENAME(ps.name) + '.' + QUOTENAME(pt.name) AS tabla_hija,
       QUOTENAME(rs.name) + '.' + QUOTENAME(rt.name) AS tabla_padre,
       fk.update_referential_action AS ua, fk.delete_referential_action AS da,
       STRING_AGG(QUOTENAME(pc.name), ',') WITHIN GROUP (ORDER BY fkc.constraint_column_id) AS cols_hija,
       STRING_AGG(QUOTENAME(rc.name), ',') WITHIN GROUP (ORDER BY fkc.constraint_column_id) AS cols_padre
  INTO #fk
  FROM sys.foreign_keys fk
  JOIN sys.tables pt  ON pt.object_id = fk.parent_object_id     JOIN sys.schemas ps ON ps.schema_id = pt.schema_id
  JOIN sys.tables rt  ON rt.object_id = fk.referenced_object_id JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
  JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
  JOIN sys.columns pc ON pc.object_id = fkc.parent_object_id     AND pc.column_id = fkc.parent_column_id
  JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
 WHERE ps.name = 'Eurovip'
   AND EXISTS (SELECT 1 FROM sys.foreign_key_columns x JOIN sys.columns c ON c.object_id = x.parent_object_id AND c.column_id = x.parent_column_id
                WHERE x.constraint_object_id = fk.object_id AND c.name = 'nombre_circuito')
 GROUP BY fk.name, ps.name, pt.name, rs.name, rt.name, fk.update_referential_action, fk.delete_referential_action;

DECLARE @sql nvarchar(max) = N'';
SELECT @sql += N'ALTER TABLE ' + tabla_hija + N' DROP CONSTRAINT ' + QUOTENAME(fk_name) + N';' + CHAR(10) FROM #fk;
EXEC sys.sp_executesql @sql;

-- 2) multimedia: quitar la regla de referencia y la unicidad que incluyen nombre_circuito (se recrean más abajo)
IF OBJECT_ID('Eurovip.multimedia', 'U') IS NOT NULL
BEGIN
    IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_Eurovip_multimedia_referencia' AND parent_object_id = OBJECT_ID('Eurovip.multimedia'))
        ALTER TABLE Eurovip.multimedia DROP CONSTRAINT CK_Eurovip_multimedia_referencia;
    IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'UQ_Eurovip_multimedia_orden' AND parent_object_id = OBJECT_ID('Eurovip.multimedia'))
        ALTER TABLE Eurovip.multimedia DROP CONSTRAINT UQ_Eurovip_multimedia_orden;
END;

-- 3) Ampliar la columna (solo si hoy mide menos de 200)
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Eurovip.circuito')               AND name = 'nombre_circuito' AND max_length BETWEEN 1 AND 199)
    ALTER TABLE Eurovip.circuito               ALTER COLUMN nombre_circuito varchar(200) NOT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Eurovip.circuito_destino')       AND name = 'nombre_circuito' AND max_length BETWEEN 1 AND 199)
    ALTER TABLE Eurovip.circuito_destino       ALTER COLUMN nombre_circuito varchar(200) NOT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Eurovip.circuito_itinerario')    AND name = 'nombre_circuito' AND max_length BETWEEN 1 AND 199)
    ALTER TABLE Eurovip.circuito_itinerario    ALTER COLUMN nombre_circuito varchar(200) NOT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Eurovip.servicio_circuito_alojamiento') AND name = 'nombre_circuito' AND max_length BETWEEN 1 AND 199)
    ALTER TABLE Eurovip.servicio_circuito_alojamiento ALTER COLUMN nombre_circuito varchar(200) NOT NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Eurovip.servicio_circuito')      AND name = 'nombre_circuito' AND max_length BETWEEN 1 AND 199)
    ALTER TABLE Eurovip.servicio_circuito      ALTER COLUMN nombre_circuito varchar(200) NOT NULL;
IF OBJECT_ID('Eurovip.multimedia', 'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Eurovip.multimedia')         AND name = 'nombre_circuito' AND max_length BETWEEN 1 AND 199)
    ALTER TABLE Eurovip.multimedia             ALTER COLUMN nombre_circuito varchar(200) NULL;

-- 4) Recrear las llaves foráneas tal cual estaban
SET @sql = N'';
SELECT @sql += N'ALTER TABLE ' + tabla_hija + N' ADD CONSTRAINT ' + QUOTENAME(fk_name) + N' FOREIGN KEY (' + cols_hija + N') REFERENCES '
             + tabla_padre + N' (' + cols_padre + N')'
             + CASE ua WHEN 1 THEN N' ON UPDATE CASCADE' WHEN 2 THEN N' ON UPDATE SET NULL' WHEN 3 THEN N' ON UPDATE SET DEFAULT' ELSE N'' END
             + CASE da WHEN 1 THEN N' ON DELETE CASCADE' WHEN 2 THEN N' ON DELETE SET NULL' WHEN 3 THEN N' ON DELETE SET DEFAULT' ELSE N'' END
             + N';' + CHAR(10) FROM #fk;
EXEC sys.sp_executesql @sql;

-- 5) multimedia: volver a poner la regla de referencia y la unicidad (definición vigente, igual que CAMBIO 64b + cruceros + inicio)
IF OBJECT_ID('Eurovip.multimedia', 'U') IS NOT NULL
BEGIN
    EXEC sys.sp_executesql N'ALTER TABLE Eurovip.multimedia ADD CONSTRAINT CK_Eurovip_multimedia_referencia CHECK (
       (tipo = ''ALOJAMIENTO'' AND id_alojamiento IS NOT NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''CIRCUITO''    AND id_alojamiento IS NULL AND nombre_circuito IS NOT NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''EXCURSION''   AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NOT NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''TRASLADO''    AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NOT NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''DESTINO''     AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NOT NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''PAIS''        AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NOT NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''HOTEL''       AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NOT NULL AND id_crucero IS NULL AND id_inicio IS NULL)
    OR (tipo = ''CRUCERO''     AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NOT NULL AND id_inicio IS NULL)
    OR (tipo = ''INICIO''      AND id_alojamiento IS NULL AND nombre_circuito IS NULL AND id_excursion IS NULL AND id_traslado IS NULL AND id_destino IS NULL AND id_pais IS NULL AND id_hotel IS NULL AND id_crucero IS NULL AND id_inicio IS NOT NULL));';
    EXEC sys.sp_executesql N'ALTER TABLE Eurovip.multimedia ADD CONSTRAINT UQ_Eurovip_multimedia_orden UNIQUE
    (tipo, id_alojamiento, nombre_circuito, id_excursion, id_traslado, id_destino, id_pais, id_hotel, id_crucero, id_inicio, uso, orden);';
END;

-- 6) Revisión: ninguna columna nombre_circuito de Eurovip debe quedar por debajo de 200 (varchar(max) = -1 está bien)
SELECT s.name AS esquema, t.name AS tabla, c.name AS columna, c.max_length AS largo_actual
  FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.schemas s ON s.schema_id = t.schema_id
 WHERE s.name = 'Eurovip' AND c.name = 'nombre_circuito' AND c.max_length <> -1 AND c.max_length < 200;   -- debe salir vacío

COMMIT;
GO

-- 7) Procedimientos que reciben el nombre (misma lógica de antes, parámetro de 200)
CREATE OR ALTER PROCEDURE Eurovip.spInsertarServicioCircuitoAlojamiento
    @nombre_circuito VARCHAR(200), @id_idioma CHAR(2), @id_alojamiento INT, @categoria VARCHAR(50), @caratula VARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM Eurovip.servicio_circuito_alojamiento
                   WHERE nombre_circuito = @nombre_circuito AND id_idioma = @id_idioma AND id_alojamiento = @id_alojamiento AND categoria = @categoria)
        INSERT INTO Eurovip.servicio_circuito_alojamiento (nombre_circuito, id_idioma, id_alojamiento, categoria, caratula)
        VALUES (@nombre_circuito, @id_idioma, @id_alojamiento, @categoria, @caratula);
END
GO
CREATE OR ALTER PROCEDURE Eurovip.spInsertaCircuitoItinerario
    @nombre_circuito VARCHAR(200), @idioma CHAR(2), @dia INT, @titulo VARCHAR(200), @descripcion VARCHAR(MAX),
    @visitas VARCHAR(MAX) = NULL, @regimen VARCHAR(MAX) = NULL, @transporte VARCHAR(MAX) = NULL,
    @tipo_alojamiento VARCHAR(MAX) = NULL, @caratula VARCHAR(200) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM Eurovip.circuito_itinerario WHERE nombre_circuito = @nombre_circuito AND id_idioma = @idioma AND dia = @dia)
        UPDATE Eurovip.circuito_itinerario
        SET titulo = @titulo, descripcion = @descripcion, visitas = @visitas, regimen = @regimen, transporte = @transporte,
            tipo_alojamiento = @tipo_alojamiento, caratula = @caratula
        WHERE nombre_circuito = @nombre_circuito AND id_idioma = @idioma AND dia = @dia;
    ELSE
        INSERT INTO Eurovip.circuito_itinerario (dia, titulo, nombre_circuito, id_idioma, descripcion, visitas, regimen, transporte, tipo_alojamiento, caratula)
        VALUES (@dia, @titulo, @nombre_circuito, @idioma, @descripcion, @visitas, @regimen, @transporte, @tipo_alojamiento, @caratula);
END
GO
