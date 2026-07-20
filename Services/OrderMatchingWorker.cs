namespace PaperTradeLab.Services;

public sealed class OrderMatchingWorker(TradingService trading, ILogger<OrderMatchingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await trading.ProcessPendingAsync(); }
            catch (Exception ex) { logger.LogError(ex,"处理待成交订单失败"); }
            await Task.Delay(TimeSpan.FromSeconds(10),stoppingToken);
        }
    }
}
