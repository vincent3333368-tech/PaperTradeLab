using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed record PrincipleTemplate(string Code, string NameKey, string DescriptionKey, decimal DefaultThreshold, decimal Minimum, decimal Maximum, string Unit);
public sealed record PrincipleEvaluation(Guid Id, string Code, decimal Threshold, string Unit, string Status, decimal? Actual, DateTimeOffset CreatedAt);
public sealed record GrowthMetricSet(int Orders, int Executions, int ActiveDays, decimal JournalCoveragePercent, decimal RejectionRatePercent, decimal CashRatioPercent, decimal LargestPositionPercent, decimal LargestSectorPercent, string? LargestSector, int FomoNotes, int Notes, int DataConfidencePercent);
public sealed record EmotionCount(string Code, int Count);
public sealed record SectorExposure(string Sector, decimal Value, decimal WeightPercent);
public sealed record ReadinessItem(string Code, bool Complete, string Evidence);
public sealed record InvestorGrowthReport(Guid AccountId, string AccountName, decimal? DisciplineScore, string EvidenceLevel, string PersonaCode, GrowthMetricSet Metrics, IReadOnlyList<EmotionCount> Emotions, IReadOnlyList<SectorExposure> SectorExposures, IReadOnlyList<PrincipleEvaluation> Principles, IReadOnlyList<string> InsightCodes, IReadOnlyList<ReadinessItem> Readiness, DateTimeOffset GeneratedAt, string DataMode);

public sealed class InvestorGrowthService(AppStore store, IMarketDataProvider market)
{
    private static readonly PrincipleTemplate[] Templates =
    [
        new("MAX_DAILY_TRADES", "principleMaxDailyTrades", "principleMaxDailyTradesDesc", 5, 1, 50, "TRADES"),
        new("MIN_CASH_PERCENT", "principleMinCash", "principleMinCashDesc", 15, 0, 100, "PERCENT"),
        new("REQUIRE_JOURNAL", "principleJournalCoverage", "principleJournalCoverageDesc", 80, 0, 100, "PERCENT"),
        new("MAX_SECTOR_PERCENT", "principleMaxSector", "principleMaxSectorDesc", 50, 1, 100, "PERCENT")
    ];

    public IReadOnlyList<PrincipleTemplate> GetTemplates() => Templates;

    public InvestorGrowthReport Build(Guid userId, Guid accountId)
    {
        var account = store.State.Accounts.SingleOrDefault(x => x.Id == accountId && x.UserId == userId)
            ?? throw new KeyNotFoundException("Account not found");
        var orders = store.State.Orders.Where(x => x.AccountId == accountId).ToArray();
        var executions = store.State.Executions.Where(x => x.AccountId == accountId).OrderBy(x => x.ExecutedAt).ToArray();
        var positions = store.State.Positions.Where(x => x.AccountId == accountId && x.Quantity > 0).ToArray();
        var notes = store.State.TradeNotes.Where(x => x.AccountId == accountId).ToArray();
        var rules = store.State.TradingPrinciples.Where(x => x.AccountId == accountId && x.IsEnabled).OrderBy(x => x.CreatedAt).ToArray();

        var positionRows = positions.Select(position =>
        {
            var instrument = market.Find(position.InstrumentId);
            if (instrument is null) return new { position.InstrumentId, Sector = "Unknown", Value = 0m };
            var quote = market.GetQuote(position.InstrumentId);
            var value = position.Quantity * quote.Price * market.Fx(instrument.Currency, account.BaseCurrency);
            return new { position.InstrumentId, Sector = instrument.Sector, Value = value };
        }).ToArray();
        var marketValue = positionRows.Sum(x => x.Value);
        var equity = account.Cash + marketValue;
        var cashRatio = equity <= 0 ? 0 : Math.Round(account.Cash / equity * 100, 1);
        var largestPosition = equity <= 0 || positionRows.Length == 0 ? 0 : Math.Round(positionRows.Max(x => x.Value) / equity * 100, 1);
        var sectors = positionRows.GroupBy(x => x.Sector).Select(group => new SectorExposure(group.Key, Math.Round(group.Sum(x => x.Value), 2), equity <= 0 ? 0 : Math.Round(group.Sum(x => x.Value) / equity * 100, 1))).OrderByDescending(x => x.WeightPercent).ToArray();
        var largestSector = sectors.FirstOrDefault();

        var activeDays = executions.Select(x => x.ExecutedAt.UtcDateTime.Date).Distinct().Count();
        var journalCoverage = executions.Length == 0 ? 0 : Math.Min(100, Math.Round((decimal)notes.Length / executions.Length * 100, 1));
        var rejected = orders.Count(x => x.Status == "REJECTED");
        var rejectionRate = orders.Length == 0 ? 0 : Math.Round((decimal)rejected / orders.Length * 100, 1);
        var fomoNotes = notes.Count(x => x.Emotion.Equals("EXCITED", StringComparison.OrdinalIgnoreCase));
        var confidence = Math.Min(100, executions.Length * 7 + notes.Length * 10 + activeDays * 4);
        var metrics = new GrowthMetricSet(orders.Length, executions.Length, activeDays, journalCoverage, rejectionRate, cashRatio, largestPosition, largestSector?.WeightPercent ?? 0, largestSector?.Sector, fomoNotes, notes.Length, confidence);

        decimal? score = null;
        if (executions.Length > 0)
        {
            var penalty = Math.Min(20, rejectionRate * .2m)
                + Math.Min(20, (100 - journalCoverage) * .2m)
                + Math.Min(15, fomoNotes * 5m)
                + (cashRatio < 10 ? 10 : 0)
                + (largestPosition > account.MaxPositionPercent ? 15 : 0)
                + Math.Min(15, CountOvertradingDays(executions, 5) * 5m);
            score = Math.Round(Math.Clamp(100 - penalty, 0, 100), 0);
        }

        var persona = ResolvePersona(executions.Length, activeDays, journalCoverage, largestSector?.WeightPercent ?? 0, notes.Length);
        var evidenceLevel = executions.Length switch { 0 => "NOT_ENOUGH_DATA", < 5 => "EARLY", < 20 => "DEVELOPING", _ => "ESTABLISHED" };
        var emotions = notes.GroupBy(x => string.IsNullOrWhiteSpace(x.Emotion) ? "UNKNOWN" : x.Emotion.ToUpperInvariant()).Select(x => new EmotionCount(x.Key, x.Count())).OrderByDescending(x => x.Count).ToArray();
        var evaluations = rules.Select(rule => Evaluate(rule, executions, metrics)).ToArray();
        var insights = BuildInsights(metrics, score).ToArray();
        var readiness = new[]
        {
            new ReadinessItem("FIRST_EXECUTION", executions.Length >= 1, executions.Length.ToString()),
            new ReadinessItem("THREE_ACTIVE_DAYS", activeDays >= 3, activeDays.ToString()),
            new ReadinessItem("THREE_JOURNALS", notes.Length >= 3, notes.Length.ToString()),
            new ReadinessItem("TWO_SECTORS", sectors.Length >= 2, sectors.Length.ToString()),
            new ReadinessItem("CUSTOM_PRINCIPLE", rules.Length >= 1, rules.Length.ToString())
        };
        return new InvestorGrowthReport(account.Id, account.Name, score, evidenceLevel, persona, metrics, emotions, sectors, evaluations, insights, readiness, DateTimeOffset.UtcNow, "BEHAVIOR_ANALYTICS_V1");
    }

    public async Task<TradingPrinciple> CreateAsync(Guid userId, Guid accountId, CreateTradingPrincipleRequest request)
    {
        if (!store.State.Accounts.Any(x => x.Id == accountId && x.UserId == userId)) throw new KeyNotFoundException("Account not found");
        var code = request.Code.Trim().ToUpperInvariant();
        var template = Templates.SingleOrDefault(x => x.Code == code) ?? throw new ArgumentException("Unsupported principle");
        if (request.Threshold < template.Minimum || request.Threshold > template.Maximum) throw new ArgumentOutOfRangeException(nameof(request.Threshold), $"Threshold must be between {template.Minimum} and {template.Maximum}");
        if (store.State.TradingPrinciples.Any(x => x.AccountId == accountId && x.Code == code && x.IsEnabled)) throw new InvalidOperationException("This principle already exists");
        var rule = new TradingPrinciple { AccountId = accountId, UserId = userId, Code = code, Threshold = request.Threshold };
        return await store.WriteAsync(state => { state.TradingPrinciples.Add(rule); return rule; });
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid accountId, Guid principleId) =>
        await store.WriteAsync(state => state.TradingPrinciples.RemoveAll(x => x.Id == principleId && x.AccountId == accountId && x.UserId == userId) > 0);

    private static int CountOvertradingDays(IReadOnlyList<Execution> executions, decimal threshold) => executions.GroupBy(x => x.ExecutedAt.UtcDateTime.Date).Count(x => x.Count() > threshold);

    private static string ResolvePersona(int executions, int activeDays, decimal journalCoverage, decimal largestSector, int notes)
    {
        if (executions == 0) return "OBSERVER";
        if (largestSector >= 70) return "CONCENTRATED";
        if (activeDays > 0 && (decimal)executions / activeDays > 6) return "ACTIVE";
        if (notes >= 3 && journalCoverage >= 70) return "PLANNED";
        return "BALANCED";
    }

    private static PrincipleEvaluation Evaluate(TradingPrinciple rule, IReadOnlyList<Execution> executions, GrowthMetricSet metrics)
    {
        if (executions.Count == 0) return new PrincipleEvaluation(rule.Id, rule.Code, rule.Threshold, Templates.Single(x => x.Code == rule.Code).Unit, "WAITING", null, rule.CreatedAt);
        decimal actual;
        bool passed;
        switch (rule.Code)
        {
            case "MAX_DAILY_TRADES":
                actual = executions.GroupBy(x => x.ExecutedAt.UtcDateTime.Date).Select(x => (decimal)x.Count()).DefaultIfEmpty(0).Max();
                passed = actual <= rule.Threshold;
                break;
            case "MIN_CASH_PERCENT":
                actual = metrics.CashRatioPercent;
                passed = actual >= rule.Threshold;
                break;
            case "REQUIRE_JOURNAL":
                actual = metrics.JournalCoveragePercent;
                passed = actual >= rule.Threshold;
                break;
            case "MAX_SECTOR_PERCENT":
                actual = metrics.LargestSectorPercent;
                passed = actual <= rule.Threshold;
                break;
            default:
                return new PrincipleEvaluation(rule.Id, rule.Code, rule.Threshold, "", "WAITING", null, rule.CreatedAt);
        }
        return new PrincipleEvaluation(rule.Id, rule.Code, rule.Threshold, Templates.Single(x => x.Code == rule.Code).Unit, passed ? "PASS" : "WARN", actual, rule.CreatedAt);
    }

    private static IEnumerable<string> BuildInsights(GrowthMetricSet metrics, decimal? score)
    {
        if (metrics.Executions == 0) { yield return "START_FIRST_TRADE"; yield return "WRITE_RULE_BEFORE_TRADE"; yield break; }
        if (metrics.JournalCoveragePercent < 50) yield return "ADD_JOURNAL";
        if (metrics.FomoNotes > 0) yield return "REVIEW_FOMO";
        if (metrics.RejectionRatePercent > 10) yield return "REVIEW_REJECTIONS";
        if (metrics.LargestSectorPercent > 50) yield return "WATCH_CONCENTRATION";
        if (score >= 80 && metrics.JournalCoveragePercent >= 50 && metrics.RejectionRatePercent <= 10 && metrics.LargestSectorPercent <= 50) yield return "HEALTHY_DISCIPLINE";
    }
}
