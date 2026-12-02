/* ============================================================================
   EUROVIP - Web: abrir un circuito con nombre largo (más de 50 caracteres) daba 404
   BASE: TropitoursVDT  |  ESQUEMA: Eurovip  |  Fecha: 02/12/2026
   Correr en el 10.10.10.29. Se puede correr varias veces. No cambia datos ni la lógica.

   EXPLICACION SENCILLA
   - La web abre la ficha de un circuito con Eurovip.spPortalObtenerCircuito, que recibía el nombre en un parámetro de 50
     caracteres. «Super Egipto con crucero 3 días en el Nilo y Turquía» tiene 52: el nombre llegaba cortado, no coincidía con
     ningún circuito y la web mostraba «Esta página se fue de viaje» (404).
   - Solo se AMPLÍA ese parámetro a 200 (lo mismo que ya se hizo con la columna nombre_circuito en
     CIRCUITO_NOMBRE_200_02DIC2026.sql). El resto del procedimiento queda igual.
   ============================================================================ */
USE [TropitoursVDT];
GO
DECLARE @def nvarchar(max) = OBJECT_DEFINITION(OBJECT_ID('Eurovip.spPortalObtenerCircuito')), @nuevo nvarchar(max);
IF @def IS NULL THROW 50147, 'CAMBIO 147: no existe Eurovip.spPortalObtenerCircuito', 1;
IF @def LIKE N'%@Nombre varchar(50)%'
BEGIN
    SET @nuevo = REPLACE(@def, N'@Nombre varchar(50)', N'@Nombre varchar(200)');
    SET @nuevo = REPLACE(@nuevo, N'CREATE   PROCEDURE', N'CREATE OR ALTER PROCEDURE');
    IF @nuevo = @def OR CHARINDEX(N'CREATE OR ALTER PROCEDURE', @nuevo) = 0
        THROW 50147, 'CAMBIO 147: no se encontró el texto a cambiar en spPortalObtenerCircuito', 1;
    EXEC sys.sp_executesql @nuevo;
    PRINT 'spPortalObtenerCircuito: @Nombre ahora es varchar(200).';
END
ELSE PRINT 'spPortalObtenerCircuito ya estaba con @Nombre mayor a 50: no se cambió nada.';
GO
-- Revisión: debe mostrar @Nombre = 200
SELECT p.name AS parametro, t.name AS tipo, p.max_length AS largo
  FROM sys.parameters p JOIN sys.types t ON t.user_type_id = p.user_type_id
 WHERE p.object_id = OBJECT_ID('Eurovip.spPortalObtenerCircuito') AND p.name = '@Nombre';
GO
