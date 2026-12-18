/* =============================================================================
   CAMBIO 149 · MULTIWEB: un mismo BackOffice carga para varias webs (16/12/2026)
   -----------------------------------------------------------------------------
   Base de datos: TropitoursVDT2 (desarrollo). Rama de BackEurovip: feature/multiweb-cargas.
   Se puede correr varias veces (idempotente). NO borra ni cambia ningún dato existente.

   En palabras sencillas:
   1) Eurovip.web         → la lista de webs para las que se puede cargar (EuroVIP, GrupoVDT de cada país
                            y marcas blancas), cada una con su mercado (país) y su empresa (id_empresa).
                            Copia de VDTDESA.dbo.RelacionWeb (IdWeb, mercado y EmpresaKronos); RelacionWeb no se toca.
   2) Eurovip.usuario_web → para qué webs puede cargar cada usuario.
                            Sin filas = puede cargar para TODAS (así siguen todos los usuarios de hoy).
                            id_web = 0 también significa «todas».
                            Ej.: usuarioA sin filas (todas); usuarioX con la fila id_web 5 → solo GrupoVDT España.
   Lo que ya existía (SPEC-054) y se usa tal cual: Eurovip.carga_destino, Eurovip.mercado, Eurovip.tipo_carga,
   spCargaDestinoGuardar / Listar / Copiar / Separar / Borrar y fnPortalCargaVisible.

   Requisito: existe Eurovip.mercado (AR, CO, DO, EC, ES, US).
   Para quitarlo (solo si se descarta la rama): DROP TABLE Eurovip.usuario_web; DROP TABLE Eurovip.web;
   ============================================================================= */
SET XACT_ABORT ON;
GO

IF OBJECT_ID('Eurovip.mercado', 'U') IS NULL
    THROW 50549, N'Falta Eurovip.mercado (SPEC-054). Corre primero ese script.', 1;
GO

-- 1) Webs ---------------------------------------------------------------------
IF OBJECT_ID('Eurovip.web', 'U') IS NULL
BEGIN
    CREATE TABLE Eurovip.web (
        id_web      int           NOT NULL CONSTRAINT PK_web PRIMARY KEY,          -- = VDTDESA.dbo.RelacionWeb.IdWeb
        nombre      nvarchar(100) NOT NULL,
        marca       varchar(20)   NOT NULL CONSTRAINT CK_web_marca CHECK (marca IN ('EUROVIP', 'GRUPOVDT', 'MARCA_BLANCA', 'OTRA')),
        mercado     char(2)       NULL     CONSTRAINT FK_web_mercado REFERENCES Eurovip.mercado (codigo),
        id_empresa  int           NULL,                                            -- = RelacionWeb.EmpresaKronos
        activo      bit           NOT NULL CONSTRAINT DF_web_activo DEFAULT (1),
        orden       int           NOT NULL CONSTRAINT DF_web_orden  DEFAULT (100),
        CONSTRAINT CK_web_id CHECK (id_web > 0)
    );
END
GO

MERGE Eurovip.web AS t
USING (VALUES
    (124, N'EuroVIP Agencias',              'EUROVIP',      'DO',  3, 10),
    (125, N'EuroVIP Freelancers',           'EUROVIP',      'DO',  3, 11),
    (  5, N'GrupoVDT España (grupovdt.com)', 'GRUPOVDT',    'ES', 12, 20),
    ( 20, N'GrupoVDT Dominicana',           'GRUPOVDT',     'DO',  3, 21),
    ( 21, N'GrupoVDT Argentina',            'GRUPOVDT',     'AR',  1, 22),
    ( 22, N'GrupoVDT Colombia',             'GRUPOVDT',     'CO',  7, 23),
    ( 23, N'GrupoVDT Ecuador',              'GRUPOVDT',     'EC',  9, 24),
    ( 24, N'GrupoVDT USA',                  'GRUPOVDT',     'US',  8, 25),
    (280, N'MB - Tecnoflights',             'MARCA_BLANCA', 'ES', 12, 30),
    (341, N'MB - Traveltool',               'MARCA_BLANCA', 'ES',  1, 31),
    (365, N'MB - Innovatur',                'MARCA_BLANCA', 'ES', 12, 32)
) AS s (id_web, nombre, marca, mercado, id_empresa, orden)
ON t.id_web = s.id_web
WHEN NOT MATCHED THEN
    INSERT (id_web, nombre, marca, mercado, id_empresa, orden) VALUES (s.id_web, s.nombre, s.marca, s.mercado, s.id_empresa, s.orden);
-- Solo agrega las que faltan: si alguien ya cambió un nombre u orden, se respeta.
GO

-- 2) Webs por usuario ----------------------------------------------------------
IF OBJECT_ID('Eurovip.usuario_web', 'U') IS NULL
BEGIN
    CREATE TABLE Eurovip.usuario_web (
        usuario      varchar(50) NOT NULL,                                          -- Eurovip.usuario.userName
        id_web       int         NOT NULL CONSTRAINT CK_usuario_web_id CHECK (id_web >= 0),   -- 0 = todas
        usuario_alta varchar(50) NULL,
        fecha_alta   datetime2(0) NOT NULL CONSTRAINT DF_usuario_web_fecha DEFAULT (SYSDATETIME()),
        CONSTRAINT PK_usuario_web PRIMARY KEY (usuario, id_web)
    );
END
GO

-- 3) Comprobación (solo lectura) -----------------------------------------------
SELECT w.id_web, w.nombre, w.marca, w.mercado, w.id_empresa, w.activo, w.orden FROM Eurovip.web w ORDER BY w.orden;
SELECT u.userName, u.rol,
       ISNULL((SELECT STRING_AGG(CASE WHEN uw.id_web = 0 THEN N'Todas' ELSE w.nombre END, N', ')
                 FROM Eurovip.usuario_web uw LEFT JOIN Eurovip.web w ON w.id_web = uw.id_web
                WHERE uw.usuario = u.userName), N'Todas (sin límite)') AS puede_cargar_para
  FROM Eurovip.usuario u ORDER BY u.userName;
GO
