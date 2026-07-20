using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed record MasterDataHealth(
    string Mode,
    string SchemaVersion,
    DateTimeOffset LastSuccessfulSync,
    int TotalInstruments,
    int ActiveInstruments,
    int SuspendedInstruments,
    int MissingIsin,
    IReadOnlyDictionary<string, int> Markets,
    IReadOnlyDictionary<string, int> AssetTypes,
    IReadOnlyDictionary<string, int> Sectors);

public interface ISecurityMasterService
{
    IReadOnlyList<Instrument> Instruments { get; }
    Instrument? Find(string id);
    MasterDataHealth GetHealth();
}

public sealed class DemoSecurityMasterService : ISecurityMasterService
{
    private static readonly DateTimeOffset MasterTimestamp = new(2026, 7, 16, 0, 0, 0, TimeSpan.Zero);

    public IReadOnlyList<Instrument> Instruments { get; } = new List<Instrument>
    {
        Us("AAPL", "Apple", "Technology", 213.40m),
        Us("MSFT", "Microsoft", "Technology", 504.20m),
        Us("NVDA", "NVIDIA", "Semiconductors", 176.80m),
        Us("AMZN", "Amazon", "Consumer", 225.00m),
        Us("GOOGL", "Alphabet", "Communication", 185.00m),
        Us("META", "Meta Platforms", "Communication", 675.00m),
        Us("TSLA", "Tesla", "Automotive", 320.00m),
        Us("JPM", "JPMorgan Chase", "Financials", 280.00m, "NYSE"),
        Us("V", "Visa", "Financials", 350.00m, "NYSE"),
        Us("JNJ", "Johnson & Johnson", "Healthcare", 165.00m, "NYSE"),
        Us("XOM", "Exxon Mobil", "Energy", 115.00m, "NYSE"),
        Us("WMT", "Walmart", "Consumer", 100.00m, "NYSE"),
        Us("COST", "Costco", "Consumer", 980.00m),
        Us("AMD", "Advanced Micro Devices", "Semiconductors", 175.00m),
        Us("NFLX", "Netflix", "Communication", 1250.00m),
        Us("DIS", "Walt Disney", "Communication", 120.00m, "NYSE"),
        Us("BA", "Boeing", "Industrials", 220.00m, "NYSE"),
        Us("CAT", "Caterpillar", "Industrials", 420.00m, "NYSE"),
        Us("KO", "Coca-Cola", "Consumer", 72.00m, "NYSE"),
        Us("PFE", "Pfizer", "Healthcare", 26.00m, "NYSE"),

        Cn("600519", "贵州茅台", "Consumer Staples", 1420.00m, "SSE"),
        Cn("000001", "平安银行", "Financials", 11.80m, "SZSE"),
        Cn("601318", "中国平安", "Financials", 58.00m, "SSE"),
        Cn("600036", "招商银行", "Financials", 48.00m, "SSE"),
        Cn("000858", "五粮液", "Consumer Staples", 130.00m, "SZSE"),
        Cn("300750", "宁德时代", "New Energy", 290.00m, "SZSE"),
        Cn("002594", "比亚迪", "Automotive", 320.00m, "SZSE"),
        Cn("600900", "长江电力", "Utilities", 30.00m, "SSE"),
        Cn("601899", "紫金矿业", "Materials", 24.00m, "SSE"),
        Cn("600276", "恒瑞医药", "Healthcare", 55.00m, "SSE"),
        Cn("000333", "美的集团", "Consumer", 82.00m, "SZSE"),
        Cn("600030", "中信证券", "Financials", 32.00m, "SSE"),
        Cn("601012", "隆基绿能", "New Energy", 18.00m, "SSE"),
        Cn("600887", "伊利股份", "Consumer Staples", 30.00m, "SSE"),
        Cn("000651", "格力电器", "Consumer", 42.00m, "SZSE"),
        Cn("601088", "中国神华", "Energy", 42.00m, "SSE"),
        Cn("600406", "国电南瑞", "Technology", 25.00m, "SSE"),
        Cn("002415", "海康威视", "Technology", 32.00m, "SZSE"),
        Cn("601728", "中国电信", "Communication", 7.00m, "SSE"),
        Cn("688981", "中芯国际", "Semiconductors", 105.00m, "SSE"),

        Jp("7203", "Toyota Motor", "Automotive", 2738m),
        Jp("6758", "Sony Group", "Technology", 3800m),
        Jp("9984", "SoftBank Group", "Communication", 4200m),
        Jp("8306", "Mitsubishi UFJ", "Financials", 2100m),
        Jp("6501", "Hitachi", "Industrials", 4300m),
        Jp("7974", "Nintendo", "Communication", 14000m),
        Jp("6861", "Keyence", "Technology", 60000m),
        Jp("9432", "NTT", "Communication", 155m),
        Jp("8035", "Tokyo Electron", "Semiconductors", 28000m),
        Jp("6098", "Recruit Holdings", "Industrials", 9000m),

        Kr("005930", "Samsung Electronics", "Semiconductors", 84200m),
        Kr("000660", "SK Hynix", "Semiconductors", 280000m),
        Kr("373220", "LG Energy Solution", "New Energy", 390000m),
        Kr("207940", "Samsung Biologics", "Healthcare", 1050000m),
        Kr("005380", "Hyundai Motor", "Automotive", 220000m),
        Kr("000270", "Kia", "Automotive", 110000m),
        Kr("035420", "NAVER", "Communication", 240000m),
        Kr("035720", "Kakao", "Communication", 60000m),
        Kr("051910", "LG Chem", "Materials", 330000m),
        Kr("006400", "Samsung SDI", "New Energy", 260000m)
    };

    public Instrument? Find(string id) => Instruments.SingleOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public MasterDataHealth GetHealth() => new(
        "DEMO",
        "7.0",
        MasterTimestamp,
        Instruments.Count,
        Instruments.Count(x => x.ListingStatus == "ACTIVE"),
        Instruments.Count(x => x.IsSuspended),
        Instruments.Count(x => string.IsNullOrWhiteSpace(x.Isin)),
        Instruments.GroupBy(x => x.Market).ToDictionary(x => x.Key, x => x.Count()),
        Instruments.GroupBy(x => x.AssetType).ToDictionary(x => x.Key, x => x.Count()),
        Instruments.GroupBy(x => x.Sector).ToDictionary(x => x.Key, x => x.Count()));

    private static Instrument Us(string symbol, string name, string sector, decimal price, string exchange = "NASDAQ") => Create("US", symbol, name, sector, price, exchange, "USD", "America/New_York", "US", 1);
    private static Instrument Cn(string symbol, string name, string sector, decimal price, string exchange) => Create("CN", symbol, name, sector, price, exchange, "CNY", "Asia/Shanghai", "CN", 100);
    private static Instrument Jp(string symbol, string name, string sector, decimal price) => Create("JP", symbol, name, sector, price, "TSE", "JPY", "Asia/Tokyo", "JP", 100);
    private static Instrument Kr(string symbol, string name, string sector, decimal price) => Create("KR", symbol, name, sector, price, "KRX", "KRW", "Asia/Seoul", "KR", 1);

    private static Instrument Create(string market, string symbol, string name, string sector, decimal price, string exchange, string currency, string timeZone, string countryCode, int lotSize) =>
        new()
        {
            Id=$"{market}:{symbol}", Symbol=symbol, Name=name, Market=market, Exchange=exchange, Currency=currency,
            TimeZone=timeZone, Sector=sector, Industry=sector, CountryCode=countryCode, AssetType="EQUITY",
            ListingStatus="ACTIVE", IsSuspended=false, DataSource="DEMO_SECURITY_MASTER", LastMasterUpdate=MasterTimestamp,
            BuyLotSize=lotSize, ReferencePrice=price
        };
}
