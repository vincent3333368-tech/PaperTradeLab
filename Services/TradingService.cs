using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class TradingService(AppStore store, IMarketDataProvider market, MarketClockService clock)
{
    private static readonly string[] OpenOrderStates = ["QUEUED", "ACCEPTED"];

    public async Task<(Order? Order, string? Error)> PlaceAsync(Guid userId, Guid accountId, PlaceOrderRequest request)
    {
        var account = store.State.Accounts.SingleOrDefault(x => x.Id == accountId && x.UserId == userId);
        if (account is null) return (null, "模拟账户不存在");
        var instrument = market.Find(request.InstrumentId);
        if (instrument is null) return (null, "证券不存在");
        if (!account.AllowedMarkets.Contains(instrument.Market)) return (null, "该账户未启用此市场");

        var side = request.Side.ToUpperInvariant();
        var type = request.Type.ToUpperInvariant();
        if (side is not ("BUY" or "SELL") || type is not ("MARKET" or "LIMIT")) return (null, "订单类型无效");
        if (request.Quantity <= 0 || request.Quantity != decimal.Truncate(request.Quantity)) return (null, "数量必须是正整数");
        if (side == "BUY" && request.Quantity % instrument.BuyLotSize != 0) return (null, $"买入数量必须是 {instrument.BuyLotSize} 的整数倍");
        if (side == "SELL" && instrument.Market == "JP" && request.Quantity % instrument.BuyLotSize != 0) return (null, $"卖出数量必须是 {instrument.BuyLotSize} 的整数倍");
        if (type == "LIMIT" && request.LimitPrice is null or <= 0) return (null, "限价单需要有效限价");

        var position = store.State.Positions.SingleOrDefault(x => x.AccountId == accountId && x.InstrumentId == instrument.Id);
        if (side == "SELL" && (position is null || position.Quantity < request.Quantity)) return (null, "持仓数量不足");
        var sellable = GetSellableQuantity(accountId, instrument.Id, DateTimeOffset.UtcNow);
        if (side == "SELL" && sellable < request.Quantity) return (null, $"当前可卖 {sellable} 股；当日买入的A股需到下一交易日才可卖");

        var status = clock.GetStatus(instrument.Market);
        var quote = market.GetQuote(instrument.Id);
        var crossing = type == "MARKET" || (side == "BUY" ? quote.Price <= request.LimitPrice : quote.Price >= request.LimitPrice);
        var order = new Order {
            AccountId=accountId, InstrumentId=instrument.Id, Side=side, Type=type, Quantity=request.Quantity,
            LimitPrice=request.LimitPrice, Status=!status.IsOpen ? "QUEUED" : crossing ? "VALIDATING" : "ACCEPTED"
        };
        await store.WriteAsync(s => { s.Orders.Add(order); return order; });
        if (!status.IsOpen || !crossing) return (order, null);
        var error = await FillAsync(order.Id, quote);
        return error is null ? (order, null) : (order, error);
    }

    public async Task<string?> CancelAsync(Guid userId, Guid orderId)
    {
        var order = store.State.Orders.SingleOrDefault(x => x.Id == orderId);
        if (order is null) return "订单不存在";
        if (!store.State.Accounts.Any(x => x.Id == order.AccountId && x.UserId == userId)) return "订单不存在";
        if (!OpenOrderStates.Contains(order.Status)) return "只有排队中或已接受的订单可以撤销";
        await store.WriteAsync(s => { var current=s.Orders.Single(x=>x.Id==orderId); current.Status="CANCELLED"; current.UpdatedAt=DateTimeOffset.UtcNow; return current; });
        return null;
    }

    public async Task ProcessPendingAsync()
    {
        var ids = store.State.Orders.Where(x => OpenOrderStates.Contains(x.Status)).Select(x => x.Id).ToArray();
        foreach (var id in ids)
        {
            var order = store.State.Orders.SingleOrDefault(x => x.Id == id);
            if (order is null || !OpenOrderStates.Contains(order.Status)) continue;
            var instrument = market.Find(order.InstrumentId);
            if (instrument is null || !clock.GetStatus(instrument.Market).IsOpen) continue;
            var quote = market.GetQuote(instrument.Id);
            var crossing = order.Type == "MARKET" || (order.Side == "BUY" ? quote.Price <= order.LimitPrice : quote.Price >= order.LimitPrice);
            if (crossing) await FillAsync(order.Id, quote);
            else if (order.Status == "QUEUED") await store.WriteAsync(s => { s.Orders.Single(x=>x.Id==id).Status="ACCEPTED"; return true; });
        }
    }

    private async Task<string?> FillAsync(Guid orderId, Quote quote)
    {
        var order = store.State.Orders.Single(x => x.Id == orderId);
        var account = store.State.Accounts.Single(x => x.Id == order.AccountId);
        var instrument = market.Find(order.InstrumentId)!;
        var position = store.State.Positions.SingleOrDefault(x => x.AccountId == account.Id && x.InstrumentId == instrument.Id);
        var nativeValue = quote.Price * order.Quantity;
        var fx = market.Fx(instrument.Currency, account.BaseCurrency);
        var baseValue = nativeValue * fx;
        var fee = Math.Max(1m, Math.Round(baseValue * 0.001m, 2));

        string? rejection = null;
        if (order.Side == "BUY" && baseValue + fee > account.Cash) rejection = "成交时可用资金不足";
        if (order.Side == "SELL" && GetSellableQuantity(account.Id, instrument.Id, DateTimeOffset.UtcNow) < order.Quantity) rejection = "成交时可卖持仓不足";
        if (order.Side == "BUY" && rejection is null)
        {
            var equity = GetSummary(account).TotalEquity;
            var currentValue = position is null ? 0 : position.Quantity * quote.Price * fx;
            var percent = equity == 0 ? 100 : (currentValue + baseValue) / equity * 100;
            if (percent > account.MaxPositionPercent) rejection = $"成交后单一持仓约 {percent:F1}%，超过账户上限 {account.MaxPositionPercent:F1}%";
        }
        if (rejection is not null)
        {
            await store.WriteAsync(s => { var current=s.Orders.Single(x=>x.Id==orderId); current.Status="REJECTED"; current.RejectionReason=rejection; current.UpdatedAt=DateTimeOffset.UtcNow; return current; });
            return rejection;
        }

        await store.WriteAsync(s =>
        {
            var current=s.Orders.Single(x=>x.Id==orderId);
            if (current.Status == "FILLED") return current;
            var p=s.Positions.SingleOrDefault(x=>x.AccountId==account.Id&&x.InstrumentId==instrument.Id);
            if (order.Side == "BUY")
            {
                account.Cash -= baseValue + fee;
                if (p is null) { p=new Position { AccountId=account.Id, InstrumentId=instrument.Id }; s.Positions.Add(p); }
                p.AverageCost=((p.AverageCost*p.Quantity)+nativeValue)/(p.Quantity+order.Quantity);
                p.Quantity+=order.Quantity;
                s.Ledger.Add(new LedgerEntry { AccountId=account.Id, Type="BUY", Amount=-(baseValue+fee), Currency=account.BaseCurrency, Reference=order.Id.ToString() });
            }
            else
            {
                account.Cash += baseValue - fee;
                p!.Quantity-=order.Quantity;
                p.RealizedPnlInBaseCurrency+=(quote.Price-p.AverageCost)*order.Quantity*fx-fee;
                s.Ledger.Add(new LedgerEntry { AccountId=account.Id, Type="SELL", Amount=baseValue-fee, Currency=account.BaseCurrency, Reference=order.Id.ToString() });
            }
            current.Status="FILLED"; current.UpdatedAt=DateTimeOffset.UtcNow;
            s.Executions.Add(new Execution {
                OrderId=order.Id, AccountId=account.Id, InstrumentId=instrument.Id, Side=order.Side, Quantity=order.Quantity,
                Price=quote.Price, FeeInBaseCurrency=fee, FxRateToBase=fx,
                SellableAt=order.Side=="BUY" && !clock.Get(instrument.Market).SameDaySellAllowed ? clock.NextTradingDayStart(instrument.Market,DateTimeOffset.UtcNow) : null
            });
            return current;
        });
        await CaptureSnapshotAsync(account.UserId,account.Id);
        return null;
    }

    public async Task CaptureSnapshotAsync(Guid userId, Guid accountId)
    {
        var account=store.State.Accounts.Single(x=>x.Id==accountId&&x.UserId==userId);
        var summary=GetSummary(account);
        await store.WriteAsync(s=>
        {
            s.PortfolioSnapshots.Add(new PortfolioSnapshot { AccountId=accountId,Cash=summary.Cash,MarketValue=summary.MarketValue,TotalEquity=summary.TotalEquity });
            if (s.PortfolioSnapshots.Count(x=>x.AccountId==accountId)>1000)
            {
                var oldest=s.PortfolioSnapshots.Where(x=>x.AccountId==accountId).OrderBy(x=>x.CapturedAt).First();
                s.PortfolioSnapshots.Remove(oldest);
            }
            return true;
        });
    }

    public object GetHistory(Guid userId, Guid accountId)
    {
        if(!store.State.Accounts.Any(x=>x.Id==accountId&&x.UserId==userId)) throw new KeyNotFoundException();
        return store.State.PortfolioSnapshots.Where(x=>x.AccountId==accountId).OrderBy(x=>x.CapturedAt).Select(x=>new { x.CapturedAt,x.Cash,x.MarketValue,x.TotalEquity });
    }

    public RiskMetrics GetRisk(Guid userId, Guid accountId)
    {
        var account=store.State.Accounts.Single(x=>x.Id==accountId&&x.UserId==userId);
        var summary=GetSummary(account);
        var series=store.State.PortfolioSnapshots.Where(x=>x.AccountId==accountId).OrderBy(x=>x.CapturedAt).Select(x=>x.TotalEquity).Where(x=>x>0).ToList();
        if(series.Count==0) series.Add(summary.TotalEquity);
        var peak=series[0]; var maxDrawdown=0m;
        foreach(var value in series){peak=Math.Max(peak,value);if(peak>0)maxDrawdown=Math.Max(maxDrawdown,(peak-value)/peak*100);}
        var returns=new List<double>();
        for(var i=1;i<series.Count;i++) if(series[i-1]>0) returns.Add((double)(series[i]/series[i-1]-1));
        var mean=returns.Count==0?0:returns.Average();
        var variance=returns.Count<2?0:returns.Sum(x=>(x-mean)*(x-mean))/(returns.Count-1);
        var std=Math.Sqrt(variance); var volatility=std*Math.Sqrt(252)*100; var sharpe=std==0?0:mean/std*Math.Sqrt(252);
        var positions=store.State.Positions.Where(x=>x.AccountId==accountId&&x.Quantity>0).Select(p=>{var i=market.Find(p.InstrumentId)!;return p.Quantity*market.GetQuote(i.Id).Price*market.Fx(i.Currency,account.BaseCurrency);}).ToList();
        var largest=summary.TotalEquity<=0||positions.Count==0?0:positions.Max()/summary.TotalEquity*100;
        var cashRatio=summary.TotalEquity<=0?0:summary.Cash/summary.TotalEquity*100;
        var warnings=new List<string>();
        if(largest>account.MaxPositionPercent) warnings.Add("POSITION_LIMIT");
        if(cashRatio<5) warnings.Add("LOW_CASH");
        if(maxDrawdown>15) warnings.Add("DRAWDOWN");
        if(warnings.Count==0) warnings.Add("NONE");
        return new RiskMetrics(Math.Round(maxDrawdown,2),Math.Round((decimal)volatility,2),Math.Round((decimal)sharpe,2),Math.Round(cashRatio,2),Math.Round(largest,2),series.Count,[.. warnings]);
    }

    public object GetPortfolio(Guid userId, Guid accountId)
    {
        var account=store.State.Accounts.Single(x=>x.Id==accountId&&x.UserId==userId);
        var now=DateTimeOffset.UtcNow;
        var positions=store.State.Positions.Where(x=>x.AccountId==accountId&&x.Quantity>0).Select(p=>
        {
            var instrument=market.Find(p.InstrumentId)!; var quote=market.GetQuote(p.InstrumentId); var fx=market.Fx(instrument.Currency,account.BaseCurrency);
            var marketValue=p.Quantity*quote.Price*fx; var cost=p.Quantity*p.AverageCost*fx;
            return new { p.InstrumentId,instrument.Symbol,instrument.Name,instrument.Market,instrument.Currency,p.Quantity,SellableQuantity=GetSellableQuantity(accountId,p.InstrumentId,now),p.AverageCost,quote.Price,MarketValue=marketValue,UnrealizedPnl=marketValue-cost,p.RealizedPnlInBaseCurrency };
        }).ToList();
        return new { Account=account,Summary=GetSummary(account),Positions=positions };
    }

    private decimal GetSellableQuantity(Guid accountId, string instrumentId, DateTimeOffset now)
    {
        var eligibleBuys=store.State.Executions.Where(x=>x.AccountId==accountId&&x.InstrumentId==instrumentId&&x.Side=="BUY"&&(x.SellableAt is null||x.SellableAt<=now)).Sum(x=>x.Quantity);
        var sells=store.State.Executions.Where(x=>x.AccountId==accountId&&x.InstrumentId==instrumentId&&x.Side=="SELL").Sum(x=>x.Quantity);
        return Math.Max(0,eligibleBuys-sells);
    }

    private PortfolioSummary GetSummary(SimulationAccount account)
    {
        var value=store.State.Positions.Where(x=>x.AccountId==account.Id&&x.Quantity>0).Sum(p=>{var i=market.Find(p.InstrumentId)!;return p.Quantity*market.GetQuote(i.Id).Price*market.Fx(i.Currency,account.BaseCurrency);});
        var total=account.Cash+value; var pnl=total-account.InitialCash;
        return new PortfolioSummary(account.Cash,value,total,pnl,account.InitialCash==0?0:pnl/account.InitialCash*100);
    }
}
