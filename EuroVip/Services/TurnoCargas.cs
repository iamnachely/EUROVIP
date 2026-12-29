using System.Data;
using System.Data.SqlClient;
using Dapper;

namespace EuroVip.Services
{
    /// <summary>
    /// CAMBIO 152: las cargas de ofertas, paquetes y circuitos se crean de una en una. Si dos personas cargaban a la vez (por ejemplo
    /// una para EuroVIP y otra para GrupoVDT), SQL Server cancelaba una de las dos por interbloqueo (error 1205) y no se cargaba nada.
    /// Ahora la segunda espera su turno. El turno es de la transacción: se suelta solo al confirmar o deshacer.
    /// </summary>
    public static class TurnoCargas
    {
        private const int EsperaSegundos = 300;

        public static async Task EsperarAsync(SqlConnection cn, SqlTransaction tx)
        {
            var r = await cn.ExecuteScalarAsync<int>(@"
                DECLARE @r int;
                EXEC @r = sp_getapplock @Resource = N'Eurovip.crear_servicios', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = @ms;
                SELECT @r;", new { ms = EsperaSegundos * 1000 }, tx, commandTimeout: EsperaSegundos + 15);
            if (r < 0) throw new InvalidOperationException("hay otra carga grande en marcha y no terminó a tiempo. Espera unos minutos y vuelve a cargar.");
        }
    }
}
