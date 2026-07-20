using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class BacktestService(IMarketDataProvider market)
{
    private const decimal FeeRate = 0.001m;

    public BacktestResult Run(BacktestRequest request)
    {
        var instrument = market.Find(request.InstrumentId) ?? throw new KeyNotFoundException("Instrument not found");
        var candles = market.GetCandles(instrument.Id, 260);
        var capital = Math.Clamp(request.InitialCapital, 1_000m, 100_000_000m);
        var shortWindow = Math.Clamp(request.ShortWindow, 3, 60);
        var longWindow = Math.Clamp(request.LongWindow, shortWindow + 2, 200);
        var strategy = request.Strategy.ToUpperInvariant() switch
        {
            "BUY_HOLD" => "BUY_HOLD",
            "MOMENTUM" => "MOMENTUM",
            _ => "SMA_CROSS"
        };

        decimal cash = capital, quantity = 0;
        var trades = new List<BacktestTrade>();
        var curve = new List<BacktestPoint>();
        var firstClose = candles[0].Close;

        for (var i = 0; i < candles.Count; i++)
        {
            var candle = candles[i];
            var shouldOwn = strategy switch
            {
                "BUY_HOLD" => true,
                "MOMENTUM" => i >= 20 && candle.Close > candles[i - 20].Close,
                _ => i >= longWindow && Average(candles, i, shortWindow) > Average(candles, i, longWindow)
            };

            if (shouldOwn && quantity == 0)
            {
                quantity = Math.Floor(cash / (candle.Close * (1 + FeeRate)) * 1_000_000m) / 1_000_000m;
                var cost = quantity * candle.Close;
                cash -= cost + cost * FeeRate;
                trades.Add(new BacktestTrade(candle.Time, "BUY", candle.Close, quantity, strategy == "BUY_HOLD" ? "Initial allocation" : "Signal turned positive"));
            }
            else if (!shouldOwn && quantity > 0)
            {
                var proceeds = quantity * candle.Close;
                cash += proceeds - proceeds * FeeRate;
                trades.Add(new BacktestTrade(candle.Time, "SELL", candle.Close, quantity, "Signal turned negative"));
                quantity = 0;
            }

            var equity = cash + quantity * candle.Close;
            var benchmark = capital * candle.Close / firstClose;
            curve.Add(new BacktestPoint(candle.Time, Math.Round(equity, 2), Math.Round(benchmark, 2)));
        }

        var finalEquity = curve[^1].Equity;
        var returns = curve.Zip(curve.Skip(1), (a, b) => a.Equity == 0 ? 0m : b.Equity / a.Equity - 1).ToArray();
        var volatility = StandardDeviation(returns) * (decimal)Math.Sqrt(252) * 100;
        var average = returns.Length == 0 ? 0 : returns.Average();
        var dailyStd = StandardDeviation(returns);
        var sharpe = dailyStd == 0 ? 0 : average / dailyStd * (decimal)Math.Sqrt(252);
        var peak = curve[0].Equity;
        decimal maxDrawdown = 0;
        foreach (var point in curve)
        {
            peak = Math.Max(peak, point.Equity);
            if (peak > 0) maxDrawdown = Math.Max(maxDrawdown, (peak - point.Equity) / peak * 100);
        }

        return new BacktestResult(instrument.Id, strategy, capital, finalEquity,
            Math.Round((finalEquity / capital - 1) * 100, 2),
            Math.Round((candles[^1].Close / firstClose - 1) * 100, 2),
            Math.Round(maxDrawdown, 2), Math.Round(volatility, 2), Math.Round(sharpe, 2),
            trades.Count, curve, trades.TakeLast(30).ToList(), "DEMO");
    }

    private static decimal Average(IReadOnlyList<Candle> candles, int end, int window) =>
        candles.Skip(end - window + 1).Take(window).Average(x => x.Close);

    private static decimal StandardDeviation(IReadOnlyCollection<decimal> values)
    {
        if (values.Count < 2) return 0;
        var mean = values.Average();
        return (decimal)Math.Sqrt((double)(values.Sum(x => (x - mean) * (x - mean)) / (values.Count - 1)));
    }
}
