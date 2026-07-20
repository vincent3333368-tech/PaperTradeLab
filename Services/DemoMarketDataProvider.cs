using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public interface IMarketDataProvider
{
    IReadOnlyList<Instrument> Instruments { get; }
    Instrument? Find(string id);
    Quote GetQuote(string id);
    IReadOnlyList<Candle> GetCandles(string id, int days = 120);
    IReadOnlyList<CorporateAction> GetCorporateActions(string id);
    decimal Fx(string from, string to);
}

public sealed class DemoMarketDataProvider(ISecurityMasterService securityMaster) : IMarketDataProvider
{
    public IReadOnlyList<Instrument> Instruments => securityMaster.Instruments;

    private static readonly Dictionary<string, decimal> ToCny = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CNY"] = 1m, ["USD"] = 7.20m, ["JPY"] = 0.048m, ["KRW"] = 0.0052m
    };

    public Instrument? Find(string id) => securityMaster.Find(id);

    public Quote GetQuote(string id)
    {
        var instrument = Find(id) ?? throw new KeyNotFoundException("Instrument not found");
        var minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        var seed = Math.Abs(HashCode.Combine(id, minute));
        var movement = ((seed % 201) - 100) / 10000m;
        var price = Math.Round(instrument.ReferencePrice * (1 + movement), instrument.ReferencePrice >= 1000 ? 0 : 2);
        return new Quote { InstrumentId=id, Price=price, PreviousClose=instrument.ReferencePrice, Currency=instrument.Currency, SourceTimestamp=DateTimeOffset.UtcNow, DataMode="DEMO" };
    }

    public IReadOnlyList<Candle> GetCandles(string id, int days = 120)
    {
        var instrument = Find(id) ?? throw new KeyNotFoundException("Instrument not found");
        var random = new Random(StringComparer.Ordinal.GetHashCode(id));
        var result = new List<Candle>();
        var close = instrument.ReferencePrice * 0.78m;
        var date = DateTimeOffset.UtcNow.Date.AddDays(-365);
        while (result.Count < 260)
        {
            date=date.AddDays(1);
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            var open = close;
            close = Math.Max(0.01m, open * (1 + (decimal)(random.NextDouble() - 0.47) * 0.035m));
            var high = Math.Max(open, close) * (1 + (decimal)random.NextDouble() * 0.012m);
            var low = Math.Min(open, close) * (1 - (decimal)random.NextDouble() * 0.012m);
            result.Add(new Candle { Time=date, Open=open, High=high, Low=low, Close=close, Volume=random.Next(500_000, 9_000_000) });
        }
        var scale=instrument.ReferencePrice/result[^1].Close;
        var scaled=result.Select(x=>new Candle { Time=x.Time,Open=Math.Round(x.Open*scale,2),High=Math.Round(x.High*scale,2),Low=Math.Round(x.Low*scale,2),Close=Math.Round(x.Close*scale,2),Volume=x.Volume }).ToList();
        return scaled.TakeLast(Math.Clamp(days,5,260)).ToList();
    }

    public IReadOnlyList<CorporateAction> GetCorporateActions(string id)
    {
        var instrument=Find(id) ?? throw new KeyNotFoundException("Instrument not found");
        var actions=new List<CorporateAction>();
        const string suffix=" (DEMO, not an actual corporate action)";
        if (instrument.Market=="US") actions.Add(new CorporateAction { Id=$"{id}:demo-dividend",InstrumentId=id,Type="DIVIDEND",ExDate=new DateTimeOffset(2026,5,12,0,0,0,TimeSpan.Zero),CashAmount=Math.Round(instrument.ReferencePrice*0.0012m,2),Currency=instrument.Currency,Description="Demo cash dividend"+suffix });
        if (instrument.Market=="CN") actions.Add(new CorporateAction { Id=$"{id}:demo-dividend",InstrumentId=id,Type="DIVIDEND",ExDate=new DateTimeOffset(2026,6,18,0,0,0,TimeSpan.Zero),CashAmount=Math.Round(instrument.ReferencePrice*0.006m,2),Currency=instrument.Currency,Description="Demo cash dividend"+suffix });
        if (instrument.Market=="JP") actions.Add(new CorporateAction { Id=$"{id}:demo-split",InstrumentId=id,Type="SPLIT",ExDate=new DateTimeOffset(2026,4,1,0,0,0,TimeSpan.Zero),Ratio=2m,Currency=instrument.Currency,Description="Demo 1-for-2 split"+suffix });
        return actions;
    }

    public decimal Fx(string from, string to) => ToCny[from] / ToCny[to];
}
