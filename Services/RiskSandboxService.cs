using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class RiskSandboxService(AppStore store, ISecurityMasterService securityMaster, IMarketDataProvider market)
{
    private sealed record Scenario(string Code, string NameKey, string DescriptionKey, string Severity, decimal BaseShock, IReadOnlyDictionary<string, decimal> SectorShocks, string[] Lessons);
    private sealed record Exposure(string InstrumentId, string Symbol, string Name, string Market, string Sector, decimal CurrentValue, decimal WeightPercent, decimal ShockPercent, decimal StressedValue);

    private static readonly decimal[] ReplayFactors = [0m,.04m,.09m,.15m,.23m,.34m,.47m,.61m,.74m,.86m,.95m,1m,.97m,.93m,.90m,.88m,.86m,.84m];

    private static readonly IReadOnlyDictionary<string, Scenario> Scenarios = new Dictionary<string, Scenario>(StringComparer.OrdinalIgnoreCase)
    {
        ["PANDEMIC_CRASH"] = new("PANDEMIC_CRASH","scenarioPandemic","scenarioPandemicDesc","SEVERE",-24m,new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["Energy"]=-38m,["Industrials"]=-32m,["Financials"]=-29m,["Consumer"]=-27m,["Automotive"]=-34m,["Healthcare"]=-12m,["Technology"]=-20m,["Semiconductors"]=-23m
        },["lessonCash","lessonDiversification","lessonRecovery"]),
        ["RATE_SHOCK"] = new("RATE_SHOCK","scenarioRates","scenarioRatesDesc","HIGH",-14m,new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["Technology"]=-25m,["Semiconductors"]=-29m,["Communication"]=-22m,["New Energy"]=-27m,["Financials"]=-9m,["Energy"]=-7m,["Utilities"]=-13m
        },["lessonDuration","lessonValuation","lessonRebalance"]),
        ["LIQUIDITY_FREEZE"] = new("LIQUIDITY_FREEZE","scenarioLiquidity","scenarioLiquidityDesc","HIGH",-19m,new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["Financials"]=-31m,["Materials"]=-24m,["Automotive"]=-25m,["Industrials"]=-23m,["Consumer Staples"]=-11m,["Healthcare"]=-13m
        },["lessonLiquidity","lessonPositionSize","lessonOrders"]),
        ["AI_BUBBLE_BURST"] = new("AI_BUBBLE_BURST","scenarioAiBubble","scenarioAiBubbleDesc","SEVERE",-8m,new Dictionary<string,decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["Semiconductors"]=-46m,["Technology"]=-37m,["Communication"]=-28m,["New Energy"]=-18m,["Financials"]=-6m,["Consumer Staples"]=-4m,["Utilities"]=-3m
        },["lessonConcentration","lessonNarrative","lessonThesis"])
    };

    public IReadOnlyList<StressScenarioSummary> GetScenarios() => Scenarios.Values.Select(x=>new StressScenarioSummary(x.Code,x.NameKey,x.DescriptionKey,ReplayFactors.Length,x.Severity)).ToArray();

    public object Run(Guid userId, Guid accountId, StressTestRequest request)
    {
        var account=store.State.Accounts.SingleOrDefault(x=>x.Id==accountId&&x.UserId==userId) ?? throw new KeyNotFoundException("Account not found");
        if(!Scenarios.TryGetValue(request.ScenarioCode,out var scenario)) throw new KeyNotFoundException("Scenario not found");

        var actualPositions=store.State.Positions.Where(x=>x.AccountId==accountId&&x.Quantity>0).ToArray();
        var actualMarketValue=actualPositions.Sum(p=>
        {
            var instrument=securityMaster.Find(p.InstrumentId)!;
            return p.Quantity*market.GetQuote(p.InstrumentId).Price*market.Fx(instrument.Currency,account.BaseCurrency);
        });
        var actualEquity=account.Cash+actualMarketValue;
        var baselineEquity=Math.Max(actualEquity,account.InitialCash);

        List<(Instrument Instrument,decimal Value)> raw;
        decimal cash;
        if(request.UseSamplePortfolio)
        {
            var allocations=new[]{("US:AAPL",.15m),("US:NVDA",.15m),("CN:600519",.20m),("JP:7203",.10m),("KR:005930",.10m)};
            raw=allocations.Select(x=>(securityMaster.Find(x.Item1)!,baselineEquity*x.Item2)).ToList();
            cash=baselineEquity*.30m;
        }
        else
        {
            raw=actualPositions.Select(p=>
            {
                var instrument=securityMaster.Find(p.InstrumentId)!;
                var value=p.Quantity*market.GetQuote(p.InstrumentId).Price*market.Fx(instrument.Currency,account.BaseCurrency);
                return (instrument,value);
            }).ToList();
            cash=account.Cash;
            baselineEquity=actualEquity;
        }

        var exposures=raw.Select(x=>
        {
            var shock=scenario.SectorShocks.TryGetValue(x.Instrument.Sector,out var sectorShock)?sectorShock:scenario.BaseShock;
            return new Exposure(x.Instrument.Id,x.Instrument.Symbol,x.Instrument.Name,x.Instrument.Market,x.Instrument.Sector,Math.Round(x.Value,2),baselineEquity==0?0:Math.Round(x.Value/baselineEquity*100,2),shock,Math.Round(x.Value*(1+shock/100),2));
        }).ToArray();

        var curve=ReplayFactors.Select((factor,index)=>
        {
            var equity=cash+exposures.Sum(x=>x.CurrentValue*(1+x.ShockPercent/100*factor));
            var loss=baselineEquity-equity;
            return new { Step=index,Label=$"T+{index}",Factor=factor,Equity=Math.Round(equity,2),Loss=Math.Round(loss,2),DrawdownPercent=baselineEquity==0?0:Math.Round(loss/baselineEquity*100,2) };
        }).ToArray();
        var worst=curve.OrderBy(x=>x.Equity).First();
        var cashRatio=baselineEquity==0?0:cash/baselineEquity*100;
        var warnings=new List<string>();
        if(exposures.Length==0)warnings.Add("NO_POSITIONS");
        if(worst.DrawdownPercent>=20)warnings.Add("SEVERE_DRAWDOWN");
        if(cashRatio<10)warnings.Add("LOW_CASH_BUFFER");
        if(exposures.Any(x=>x.WeightPercent>30))warnings.Add("CONCENTRATION");
        if(warnings.Count==0)warnings.Add("RESILIENT");

        return new
        {
            Scenario=new { scenario.Code,scenario.NameKey,scenario.DescriptionKey,scenario.Severity },
            Mode=request.UseSamplePortfolio?"SAMPLE":"ACCOUNT",
            Currency=account.BaseCurrency,
            BaselineEquity=Math.Round(baselineEquity,2),
            StressedEquity=worst.Equity,
            WorstLoss=worst.Loss,
            WorstDrawdownPercent=worst.DrawdownPercent,
            Cash=Math.Round(cash,2),
            CashRatioPercent=Math.Round(cashRatio,2),
            Exposures=exposures,
            Curve=curve,
            Warnings=warnings,
            Lessons=scenario.Lessons,
            DataMode="DEMO_STRESS_MODEL",
            IsPersisted=false
        };
    }
}
