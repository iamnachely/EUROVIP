using EuroVip.Repositories;

namespace EuroVip.Services
{
    /// <summary>
    /// Slides del carrusel programados (Home de la web): cada minuto activa los que ya llegaron a su inicio y desactiva los que llegaron a su fin.
    /// Solo toca slides con fecha de inicio y/o fin; los demás (manuales) no se tocan. Es seguro que corra también en una copia local:
    /// el resultado depende solo de la hora y de las fechas guardadas.
    /// </summary>
    public class SliderProgramadoWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<SliderProgramadoWorker> _log;

        public SliderProgramadoWorker(IServiceScopeFactory scopes, ILogger<SliderProgramadoWorker> log) { _scopes = scopes; _log = log; }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    var n = await scope.ServiceProvider.GetRequiredService<IHomeWebRepository>().AplicarProgramacionAsync();
                    if (n > 0) _log.LogInformation("Sliders programados: {N} slide(s) activados o desactivados por su fecha.", n);
                }
                catch (Exception ex) { _log.LogError(ex, "Sliders programados: error al revisar"); }
                try { await Task.Delay(TimeSpan.FromSeconds(60), ct); } catch (OperationCanceledException) { return; }
            }
        }
    }
}
