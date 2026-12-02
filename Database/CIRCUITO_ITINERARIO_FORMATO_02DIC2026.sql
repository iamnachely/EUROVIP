/* ============================================================================
   EUROVIP - Circuitos: Visitas, Régimen, Transporte y Alojamiento del día con FORMATO (negrita, viñetas, numeración)
   BASE: TropitoursVDT  |  ESQUEMA: Eurovip  |  Fecha: 02/12/2026
   Correr en el 10.10.10.29 ANTES de publicar BackEurovip. Se puede correr varias veces. No borra ni cambia datos.

   EXPLICACION SENCILLA
   - Esos cuatro campos del itinerario por día ahora usan el mismo editor de «Información para el cliente» y se guardan como HTML
     (las etiquetas ocupan espacio). Por eso Régimen, Transporte y Alojamiento pasan a texto largo (varchar(max)); Visitas ya lo era.
   - Es solo AMPLIAR: lo que hay hoy (texto plano) queda igual y se sigue viendo bien.
   - El procedimiento que guarda el día acepta los nuevos tamaños (misma lógica de antes).
   ============================================================================ */
USE [TropitoursVDT];
GO
ALTER TABLE Eurovip.circuito_itinerario ALTER COLUMN regimen          varchar(max) NULL;
ALTER TABLE Eurovip.circuito_itinerario ALTER COLUMN transporte       varchar(max) NULL;
ALTER TABLE Eurovip.circuito_itinerario ALTER COLUMN tipo_alojamiento varchar(max) NULL;
GO
CREATE OR ALTER PROCEDURE Eurovip.spInsertaCircuitoItinerario
    @nombre_circuito VARCHAR(50), @idioma CHAR(2), @dia INT, @titulo VARCHAR(200), @descripcion VARCHAR(MAX),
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
