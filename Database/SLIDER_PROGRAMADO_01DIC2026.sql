/* ============================================================================
   EUROVIP - Home de la web: SLIDERS PROGRAMADOS (inicio y fin opcionales)
   BASE: TropitoursVDT  |  ESQUEMA: Eurovip  |  Fecha: 01/12/2026
   Correr en el 10.10.10.29 ANTES de publicar BackEurovip. Se puede correr varias veces. No borra ni cambia datos.

   EXPLICACION SENCILLA
   - Cada slide puede tener, si se quiere, una fecha/hora de INICIO y/o de FIN. Las dos son opcionales:
        · sin fechas ............ normal: lo activas o desactivas tú a mano (como hasta hoy)
        · solo inicio ........... se activa solo cuando llega esa fecha y se queda activo
        · solo fin .............. está activo ya y se desactiva solo al llegar el fin
        · inicio y fin .......... se activa al inicio y se desactiva al fin
   - Las columnas nuevas quedan en NULL: ningún slide existente cambia.
   - La web sigue leyendo la columna "activo" como siempre; BackEurovip la pone en 1 / 0 según las fechas (cada minuto).
   ============================================================================ */
USE [TropitoursVDT];
GO
IF COL_LENGTH('Eurovip.carrusel', 'inicio_programado') IS NULL
    ALTER TABLE Eurovip.carrusel ADD inicio_programado datetime NULL;
GO
IF COL_LENGTH('Eurovip.carrusel', 'fin_programado') IS NULL
    ALTER TABLE Eurovip.carrusel ADD fin_programado datetime NULL;
GO
SELECT id_carrusel, ruta, activo, inicio_programado, fin_programado FROM Eurovip.carrusel WHERE ISNULL(formato, '1') = '1' ORDER BY orden;
GO
