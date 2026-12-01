/* ============================================================================
   EUROVIP - Circuitos: Visitas, Régimen, Transporte y Alojamiento del día como LISTAS (varias líneas)
   BASE: TropitoursVDT  |  ESQUEMA: Eurovip  |  Fecha: 01/12/2026
   Correr en el 10.10.10.29 ANTES de publicar BackEurovip. Se puede correr varias veces. No borra ni cambia datos.

   EXPLICACION SENCILLA
   - En el itinerario de cada día, esos cuatro campos ahora se escriben en varias líneas (una por elemento, con viñetas).
   - Régimen y Transporte pasan de 200 a 1000 caracteres y Alojamiento de 20 a 500, para que quepan las listas.
     Visitas ya era de texto largo. Es solo AMPLIAR el tamaño: los datos de hoy quedan igual.
   - El procedimiento que guarda el día acepta los nuevos tamaños (misma lógica de antes).
   ============================================================================ */
USE [TropitoursVDT];
GO
ALTER TABLE Eurovip.circuito_itinerario ALTER COLUMN regimen          varchar(1000) NULL;
ALTER TABLE Eurovip.circuito_itinerario ALTER COLUMN transporte       varchar(1000) NULL;
ALTER TABLE Eurovip.circuito_itinerario ALTER COLUMN tipo_alojamiento varchar(500)  NULL;
GO
CREATE OR ALTER PROCEDURE Eurovip.spInsertaCircuitoItinerario
    @nombre_circuito VARCHAR(50), @idioma CHAR(2), @dia INT, @titulo VARCHAR(200), @descripcion VARCHAR(MAX),
    @visitas VARCHAR(MAX) = NULL, @regimen VARCHAR(1000) = NULL, @transporte VARCHAR(1000) = NULL,
    @tipo_alojamiento VARCHAR(500) = NULL, @caratula VARCHAR(200) = NULL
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
