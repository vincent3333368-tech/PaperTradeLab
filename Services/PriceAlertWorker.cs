using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class PriceAlertWorker(AppStore store, IMarketDataProvider market, ILogger<PriceAlertWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var active = store.State.PriceAlerts.Where(x=>x.IsActive).ToList();
                foreach (var alert in active)
                {
                    var quote=market.GetQuote(alert.InstrumentId);
                    var triggered=alert.Direction=="ABOVE"?quote.Price>=alert.TargetPrice:quote.Price<=alert.TargetPrice;
                    if(!triggered)continue;
                    await store.WriteAsync(s=>
                    {
                        var current=s.PriceAlerts.SingleOrDefault(x=>x.Id==alert.Id);
                        if(current is null||!current.IsActive)return false;
                        current.IsActive=false;current.TriggeredAt=DateTimeOffset.UtcNow;
                        s.Notifications.Add(new UserNotification { UserId=current.UserId,Type="PRICE_ALERT",TitleKey="notification.priceAlert",Message=$"{current.InstrumentId}|{quote.Price}|{current.TargetPrice}|{current.Direction}" });
                        s.AuditLogs.Add(new AuditLog { UserId=current.UserId,Action="ALERT_TRIGGERED",EntityType="PRICE_ALERT",EntityId=current.Id.ToString(),Detail=$"price={quote.Price}" });
                        return true;
                    });
                }
            }
            catch(Exception ex){logger.LogError(ex,"Price alert check failed");}
            await Task.Delay(TimeSpan.FromSeconds(15),stoppingToken);
        }
    }
}
