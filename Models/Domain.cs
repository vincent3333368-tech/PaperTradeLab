namespace PaperTradeLab.Models;

public sealed class AppState
{
    public List<User> Users { get; set; } = [];
    public List<SimulationAccount> Accounts { get; set; } = [];
    public List<Order> Orders { get; set; } = [];
    public List<Execution> Executions { get; set; } = [];
    public List<Position> Positions { get; set; } = [];
    public List<LedgerEntry> Ledger { get; set; } = [];
    public List<PortfolioSnapshot> PortfolioSnapshots { get; set; } = [];
    public List<TradeNote> TradeNotes { get; set; } = [];
    public List<WatchlistItem> Watchlist { get; set; } = [];
    public List<PriceAlert> PriceAlerts { get; set; } = [];
    public List<UserNotification> Notifications { get; set; } = [];
    public List<AuditLog> AuditLogs { get; set; } = [];
    public List<TradingPrinciple> TradingPrinciples { get; set; } = [];
    public List<LearningCaseAttempt> LearningCaseAttempts { get; set; } = [];
}

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public required string DisplayName { get; set; }
    public required string PasswordHash { get; set; }
    public required string PasswordSalt { get; set; }
    public bool IsAdmin { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class SimulationAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string Name { get; set; }
    public required string BaseCurrency { get; set; }
    public decimal InitialCash { get; set; }
    public decimal Cash { get; set; }
    public string[] AllowedMarkets { get; set; } = [];
    public string StrategyName { get; set; } = "自主练习";
    public string HoldingHorizon { get; set; } = "中长期";
    public decimal MaxPositionPercent { get; set; } = 30m;
    public bool AllowShort { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Instrument
{
    public required string Id { get; init; }
    public required string Symbol { get; init; }
    public required string Name { get; init; }
    public required string Market { get; init; }
    public required string Exchange { get; init; }
    public required string Currency { get; init; }
    public required string TimeZone { get; init; }
    public string Sector { get; init; } = "Other";
    public string Industry { get; init; } = "Other";
    public string CountryCode { get; init; } = "";
    public string AssetType { get; init; } = "EQUITY";
    public string ListingStatus { get; init; } = "ACTIVE";
    public bool IsSuspended { get; init; }
    public string? Isin { get; init; }
    public string? Figi { get; init; }
    public string DataSource { get; init; } = "DEMO_SECURITY_MASTER";
    public DateTimeOffset LastMasterUpdate { get; init; } = new(2026, 7, 16, 0, 0, 0, TimeSpan.Zero);
    public int BuyLotSize { get; init; } = 1;
    public decimal ReferencePrice { get; init; }
}

public sealed class MarketDefinition
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string Exchange { get; init; }
    public required string Currency { get; init; }
    public required string IanaTimeZone { get; init; }
    public required string WindowsTimeZone { get; init; }
    public required string[] Sessions { get; init; }
    public required string[] Holidays2026 { get; init; }
    public required string RuleSummary { get; init; }
    public int BuyLotSize { get; init; } = 1;
    public bool SameDaySellAllowed { get; init; } = true;
}

public sealed record MarketStatus(
    string Code,
    string Name,
    string Exchange,
    string Currency,
    string TimeZone,
    DateTimeOffset LocalTime,
    bool IsTradingDay,
    bool IsOpen,
    string State,
    DateTimeOffset? NextOpen,
    string[] Sessions,
    string RuleSummary,
    string DataMode);

public sealed class Quote
{
    public required string InstrumentId { get; init; }
    public decimal Price { get; init; }
    public decimal PreviousClose { get; init; }
    public decimal ChangePercent => PreviousClose == 0 ? 0 : Math.Round((Price - PreviousClose) / PreviousClose * 100, 2);
    public required string Currency { get; init; }
    public DateTimeOffset SourceTimestamp { get; init; }
    public string DataMode { get; init; } = "DEMO";
    public int DelaySeconds { get; init; }
}

public sealed class Candle
{
    public DateTimeOffset Time { get; init; }
    public decimal Open { get; init; }
    public decimal High { get; init; }
    public decimal Low { get; init; }
    public decimal Close { get; init; }
    public long Volume { get; init; }
}

public sealed class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public required string InstrumentId { get; set; }
    public required string Side { get; set; }
    public required string Type { get; set; }
    public decimal Quantity { get; set; }
    public decimal? LimitPrice { get; set; }
    public string Status { get; set; } = "SUBMITTED";
    public string? RejectionReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class Execution
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid AccountId { get; set; }
    public required string InstrumentId { get; set; }
    public required string Side { get; set; }
    public decimal Quantity { get; set; }
    public decimal Price { get; set; }
    public decimal FeeInBaseCurrency { get; set; }
    public decimal FxRateToBase { get; set; }
    public DateTimeOffset? SellableAt { get; set; }
    public DateTimeOffset ExecutedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Position
{
    public Guid AccountId { get; set; }
    public required string InstrumentId { get; set; }
    public decimal Quantity { get; set; }
    public decimal AverageCost { get; set; }
    public decimal RealizedPnlInBaseCurrency { get; set; }
}

public sealed class LedgerEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public required string Type { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public string? Reference { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PortfolioSnapshot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public decimal Cash { get; set; }
    public decimal MarketValue { get; set; }
    public decimal TotalEquity { get; set; }
    public DateTimeOffset CapturedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class CorporateAction
{
    public required string Id { get; init; }
    public required string InstrumentId { get; init; }
    public required string Type { get; init; }
    public DateTimeOffset ExDate { get; init; }
    public decimal? CashAmount { get; init; }
    public decimal? Ratio { get; init; }
    public required string Currency { get; init; }
    public required string Description { get; init; }
    public string DataMode { get; init; } = "DEMO";
}

public sealed record RiskMetrics(decimal MaxDrawdownPercent, decimal AnnualizedVolatilityPercent, decimal SharpeRatio, decimal CashRatioPercent, decimal LargestPositionPercent, int SnapshotCount, string[] Warnings);

public sealed class TradeNote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public Guid UserId { get; set; }
    public required string InstrumentId { get; set; }
    public required string Thesis { get; set; }
    public required string Emotion { get; set; }
    public string? Review { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record BacktestRequest(string InstrumentId, string Strategy, decimal InitialCapital, int ShortWindow, int LongWindow);
public sealed record BacktestPoint(DateTimeOffset Time, decimal Equity, decimal Benchmark);
public sealed record BacktestTrade(DateTimeOffset Time, string Side, decimal Price, decimal Quantity, string Reason);
public sealed record BacktestResult(string InstrumentId, string Strategy, decimal InitialCapital, decimal FinalEquity, decimal TotalReturnPercent, decimal BenchmarkReturnPercent, decimal MaxDrawdownPercent, decimal AnnualizedVolatilityPercent, decimal SharpeRatio, int TradeCount, IReadOnlyList<BacktestPoint> EquityCurve, IReadOnlyList<BacktestTrade> Trades, string DataMode);
public sealed record CreateTradeNoteRequest(string InstrumentId, string Thesis, string Emotion, string? Review);

public sealed class WatchlistItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string InstrumentId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PriceAlert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string InstrumentId { get; set; }
    public required string Direction { get; set; }
    public decimal TargetPrice { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? TriggeredAt { get; set; }
}

public sealed class UserNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public required string Type { get; set; }
    public required string TitleKey { get; set; }
    public required string Message { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Detail { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TradingPrinciple
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public Guid UserId { get; set; }
    public required string Code { get; set; }
    public decimal Threshold { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LearningCaseAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid AccountId { get; set; }
    public required string CaseCode { get; set; }
    public required string Decision { get; set; }
    public int Confidence { get; set; }
    public required string Thesis { get; set; }
    public required string ExpectationGap { get; set; }
    public required string PrimaryRisk { get; set; }
    public required string Invalidation { get; set; }
    public int ProcessScore { get; set; }
    public bool IsRevealed { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RevealedAt { get; set; }
}

public sealed record CreatePriceAlertRequest(string InstrumentId, string Direction, decimal TargetPrice);

public sealed record RegisterRequest(string Email, string DisplayName, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record CreateAccountRequest(string Name, decimal InitialCash, string BaseCurrency, string[] AllowedMarkets, string StrategyName, string HoldingHorizon, decimal MaxPositionPercent);
public sealed record PlaceOrderRequest(string InstrumentId, string Side, string Type, decimal Quantity, decimal? LimitPrice);
public sealed record PortfolioSummary(decimal Cash, decimal MarketValue, decimal TotalEquity, decimal TotalPnl, decimal ReturnPercent);
public sealed record StressTestRequest(string ScenarioCode, bool UseSamplePortfolio);
public sealed record StressScenarioSummary(string Code, string NameKey, string DescriptionKey, int Steps, string Severity);
public sealed record CreateTradingPrincipleRequest(string Code, decimal Threshold);
public sealed record CreateLearningAttemptRequest(Guid AccountId, string Decision, int Confidence, string Thesis, string ExpectationGap, string PrimaryRisk, string Invalidation);
