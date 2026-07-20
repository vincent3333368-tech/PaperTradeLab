using System.Globalization;
using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class MarketClockService
{
    public IReadOnlyDictionary<string, MarketDefinition> Markets { get; }

    public MarketClockService()
    {
        Markets = new Dictionary<string, MarketDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["US"] = new() {
                Code="US", Name="美股", Exchange="NYSE / NASDAQ", Currency="USD", IanaTimeZone="America/New_York", WindowsTimeZone="Eastern Standard Time",
                Sessions=["09:30-16:00"], BuyLotSize=1, SameDaySellAllowed=true,
                Holidays2026=["2026-01-01","2026-01-19","2026-02-16","2026-04-03","2026-05-25","2026-06-19","2026-07-03","2026-09-07","2026-11-26","2026-12-25"],
                RuleSummary="核心交易 09:30–16:00 ET；1股起；本系统暂不模拟盘前盘后。"
            },
            ["CN"] = new() {
                Code="CN", Name="A股", Exchange="SSE / SZSE", Currency="CNY", IanaTimeZone="Asia/Shanghai", WindowsTimeZone="China Standard Time",
                Sessions=["09:30-11:30","13:00-15:00"], BuyLotSize=100, SameDaySellAllowed=false,
                Holidays2026=["2026-01-01","2026-01-02","2026-02-16","2026-02-17","2026-02-18","2026-02-19","2026-02-20","2026-02-23","2026-04-06","2026-05-01","2026-05-04","2026-05-05","2026-06-19","2026-09-25","2026-10-01","2026-10-02","2026-10-05","2026-10-06","2026-10-07"],
                RuleSummary="连续/收盘竞价合并模拟为 09:30–11:30、13:00–15:00；买入100股整数倍；股票当日买入次一交易日起可卖。"
            },
            ["JP"] = new() {
                Code="JP", Name="日股", Exchange="Tokyo Stock Exchange", Currency="JPY", IanaTimeZone="Asia/Tokyo", WindowsTimeZone="Tokyo Standard Time",
                Sessions=["09:00-11:30","12:30-15:30"], BuyLotSize=100, SameDaySellAllowed=true,
                Holidays2026=["2026-01-01","2026-01-02","2026-01-12","2026-02-11","2026-02-23","2026-03-20","2026-04-29","2026-05-04","2026-05-05","2026-05-06","2026-07-20","2026-08-11","2026-09-21","2026-09-22","2026-09-23","2026-10-12","2026-11-03","2026-11-23","2026-12-31"],
                RuleSummary="交易 09:00–11:30、12:30–15:30 JST；国内股票标准交易单位100股。"
            },
            ["KR"] = new() {
                Code="KR", Name="韩股", Exchange="Korea Exchange", Currency="KRW", IanaTimeZone="Asia/Seoul", WindowsTimeZone="Korea Standard Time",
                Sessions=["09:00-15:30"], BuyLotSize=1, SameDaySellAllowed=true,
                Holidays2026=["2026-01-01","2026-02-16","2026-02-17","2026-02-18","2026-03-02","2026-05-01","2026-05-05","2026-05-25","2026-08-17","2026-09-24","2026-09-25","2026-10-05","2026-10-09","2026-12-25","2026-12-31"],
                RuleSummary="常规交易 09:00–15:30 KST；股票1股起；盘前盘后暂不模拟。"
            }
        };
    }

    public MarketDefinition Get(string code) => Markets.TryGetValue(code, out var market) ? market : throw new KeyNotFoundException("市场不存在");

    public MarketStatus GetStatus(string code, DateTimeOffset? utcNow = null)
    {
        var market = Get(code);
        var now = utcNow ?? DateTimeOffset.UtcNow;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(market.WindowsTimeZone);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var tradingDay = IsTradingDay(market, DateOnly.FromDateTime(local.DateTime));
        var open = tradingDay && market.Sessions.Any(s => ContainsLocalTime(s, TimeOnly.FromDateTime(local.DateTime)));
        var state = open ? "OPEN" : tradingDay ? "CLOSED" : "HOLIDAY";
        return new MarketStatus(market.Code, market.Name, market.Exchange, market.Currency, market.IanaTimeZone, local, tradingDay, open, state, open ? null : NextOpen(market, now), market.Sessions, market.RuleSummary, "DEMO");
    }

    public bool IsTradingDay(MarketDefinition market, DateOnly date)
        => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !market.Holidays2026.Contains(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public DateTimeOffset NextTradingDayStart(string code, DateTimeOffset utcNow)
    {
        var market = Get(code); var zone = TimeZoneInfo.FindSystemTimeZoneById(market.WindowsTimeZone);
        var local = TimeZoneInfo.ConvertTime(utcNow, zone); var date = DateOnly.FromDateTime(local.DateTime).AddDays(1);
        while (!IsTradingDay(market, date)) date = date.AddDays(1);
        var start = ParseSession(market.Sessions[0]).Start;
        return new DateTimeOffset(date.ToDateTime(start), zone.GetUtcOffset(date.ToDateTime(start))).ToUniversalTime();
    }

    private DateTimeOffset NextOpen(MarketDefinition market, DateTimeOffset utcNow)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(market.WindowsTimeZone); var local = TimeZoneInfo.ConvertTime(utcNow, zone);
        var date = DateOnly.FromDateTime(local.DateTime); var time = TimeOnly.FromDateTime(local.DateTime);
        for (var i=0; i<370; i++)
        {
            if (IsTradingDay(market,date))
                foreach (var session in market.Sessions.Select(ParseSession))
                    if (i>0 || time < session.Start) { var dt=date.ToDateTime(session.Start); return new DateTimeOffset(dt,zone.GetUtcOffset(dt)).ToUniversalTime(); }
            date=date.AddDays(1); time=TimeOnly.MinValue;
        }
        throw new InvalidOperationException("无法计算下一开市时间");
    }

    private static bool ContainsLocalTime(string session, TimeOnly time) { var s=ParseSession(session); return time>=s.Start && time<s.End; }
    private static (TimeOnly Start, TimeOnly End) ParseSession(string value) { var p=value.Split('-'); return (TimeOnly.ParseExact(p[0],"HH:mm"),TimeOnly.ParseExact(p[1],"HH:mm")); }
}
