using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed record LearningSource(string Name, string Url);
public sealed record LearningCaseDefinition(string Code, string TitleKey, string SummaryKey, string Category, string Difficulty, string Market, string Instrument, string EventDate, IReadOnlyList<string> EvidenceKeys, IReadOnlyList<LearningSource> Sources, string OutcomeMove, string OutcomeTitleKey, string OutcomeSummaryKey, IReadOnlyList<string> TimelineKeys, IReadOnlyList<string> LessonKeys);
public sealed record LearningCaseSummary(string Code, string TitleKey, string SummaryKey, string Category, string Difficulty, string Market, string Instrument, string EventDate, string Status, int? ProcessScore);
public sealed record LearningCaseView(string Code, string TitleKey, string SummaryKey, string Category, string Difficulty, string Market, string Instrument, string EventDate, IReadOnlyList<string> EvidenceKeys, IReadOnlyList<LearningSource> Sources, LearningCaseAttempt? Attempt, object? Reveal);
public sealed record LearningProgress(int TotalCases, int AttemptedCases, int RevealedCases, decimal AverageProcessScore, IReadOnlyList<LearningCaseAttempt> Attempts);

public sealed class LearningCaseService(AppStore store)
{
    private static readonly LearningCaseDefinition[] Cases =
    [
        new(
            "META_2022_Q4", "caseMetaTitle", "caseMetaSummary", "EARNINGS_EXPECTATIONS", "INTERMEDIATE", "US", "META", "2022-02-02",
            ["caseMetaEvidence1", "caseMetaEvidence2", "caseMetaEvidence3", "caseMetaEvidence4"],
            [new LearningSource("Meta Q4 2021 Results", "https://investor.atmeta.com/investor-news/press-release-details/2022/Meta-Reports-Fourth-Quarter-and-Full-Year-2021-Results/default.aspx")],
            "≈ -26%", "caseMetaOutcomeTitle", "caseMetaOutcomeSummary",
            ["caseMetaTimeline1", "caseMetaTimeline2", "caseMetaTimeline3"],
            ["caseMetaLesson1", "caseMetaLesson2", "caseMetaLesson3"]),
        new(
            "NFLX_2022_Q1", "caseNetflixTitle", "caseNetflixSummary", "GROWTH_REVERSAL", "INTERMEDIATE", "US", "NFLX", "2022-04-19",
            ["caseNetflixEvidence1", "caseNetflixEvidence2", "caseNetflixEvidence3", "caseNetflixEvidence4"],
            [new LearningSource("Netflix Q1 2022 Shareholder Letter (SEC)", "https://www.sec.gov/Archives/edgar/data/1065280/000106528022000144/ex991_q122.htm")],
            "≈ -35%", "caseNetflixOutcomeTitle", "caseNetflixOutcomeSummary",
            ["caseNetflixTimeline1", "caseNetflixTimeline2", "caseNetflixTimeline3"],
            ["caseNetflixLesson1", "caseNetflixLesson2", "caseNetflixLesson3"]),
        new(
            "SVB_2023", "caseSvbTitle", "caseSvbSummary", "LIQUIDITY_RISK", "ADVANCED", "US", "SIVB", "2023-03-08",
            ["caseSvbEvidence1", "caseSvbEvidence2", "caseSvbEvidence3", "caseSvbEvidence4"],
            [new LearningSource("Federal Reserve SVB Review", "https://www.federalreserve.gov/publications/2023-April-SVB-Key-Takeaways.htm")],
            "CLOSED", "caseSvbOutcomeTitle", "caseSvbOutcomeSummary",
            ["caseSvbTimeline1", "caseSvbTimeline2", "caseSvbTimeline3"],
            ["caseSvbLesson1", "caseSvbLesson2", "caseSvbLesson3"])
    ];

    public IReadOnlyList<LearningCaseSummary> GetCatalog(Guid userId) => Cases.Select(item =>
    {
        var attempt = store.State.LearningCaseAttempts.SingleOrDefault(x => x.UserId == userId && x.CaseCode == item.Code);
        var status = attempt is null ? "NOT_STARTED" : attempt.IsRevealed ? "REVEALED" : "DECIDED";
        return new LearningCaseSummary(item.Code, item.TitleKey, item.SummaryKey, item.Category, item.Difficulty, item.Market, item.Instrument, item.EventDate, status, attempt?.ProcessScore);
    }).ToArray();

    public LearningCaseView Get(Guid userId, string code)
    {
        var item = Find(code);
        var attempt = store.State.LearningCaseAttempts.SingleOrDefault(x => x.UserId == userId && x.CaseCode == item.Code);
        return new LearningCaseView(item.Code, item.TitleKey, item.SummaryKey, item.Category, item.Difficulty, item.Market, item.Instrument, item.EventDate, item.EvidenceKeys, item.Sources, attempt, attempt?.IsRevealed == true ? BuildReveal(item) : null);
    }

    public LearningProgress GetProgress(Guid userId)
    {
        var attempts = store.State.LearningCaseAttempts.Where(x => x.UserId == userId).OrderByDescending(x => x.CreatedAt).ToArray();
        return new LearningProgress(Cases.Length, attempts.Select(x => x.CaseCode).Distinct().Count(), attempts.Where(x => x.IsRevealed).Select(x => x.CaseCode).Distinct().Count(), attempts.Length == 0 ? 0 : Math.Round((decimal)attempts.Average(x => x.ProcessScore), 1), attempts);
    }

    public async Task<LearningCaseAttempt> SubmitAsync(Guid userId, string code, CreateLearningAttemptRequest request)
    {
        var item = Find(code);
        if (!store.State.Accounts.Any(x => x.Id == request.AccountId && x.UserId == userId)) throw new KeyNotFoundException("Account not found");
        if (store.State.LearningCaseAttempts.Any(x => x.UserId == userId && x.CaseCode == item.Code)) throw new InvalidOperationException("This case already has a locked decision");
        var decision = request.Decision.Trim().ToUpperInvariant();
        if (decision is not ("BUY" or "HOLD" or "SELL" or "WAIT")) throw new ArgumentException("Decision must be BUY, HOLD, SELL or WAIT");
        if (request.Confidence is < 1 or > 5) throw new ArgumentException("Confidence must be between 1 and 5");
        ValidateText(request.Thesis, "Thesis"); ValidateText(request.ExpectationGap, "Expectation analysis"); ValidateText(request.PrimaryRisk, "Primary risk"); ValidateText(request.Invalidation, "Invalidation condition");
        var attempt = new LearningCaseAttempt
        {
            UserId = userId, AccountId = request.AccountId, CaseCode = item.Code, Decision = decision, Confidence = request.Confidence,
            Thesis = request.Thesis.Trim(), ExpectationGap = request.ExpectationGap.Trim(), PrimaryRisk = request.PrimaryRisk.Trim(), Invalidation = request.Invalidation.Trim(),
            ProcessScore = Score(request)
        };
        return await store.WriteAsync(state => { state.LearningCaseAttempts.Add(attempt); return attempt; });
    }

    public async Task<LearningCaseView> RevealAsync(Guid userId, Guid attemptId)
    {
        var attempt = store.State.LearningCaseAttempts.SingleOrDefault(x => x.Id == attemptId && x.UserId == userId) ?? throw new KeyNotFoundException("Attempt not found");
        if (!attempt.IsRevealed)
        {
            await store.WriteAsync(state =>
            {
                var current = state.LearningCaseAttempts.Single(x => x.Id == attemptId && x.UserId == userId);
                current.IsRevealed = true; current.RevealedAt = DateTimeOffset.UtcNow; return current;
            });
        }
        return Get(userId, attempt.CaseCode);
    }

    private static LearningCaseDefinition Find(string code) => Cases.SingleOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase)) ?? throw new KeyNotFoundException("Case not found");
    private static object BuildReveal(LearningCaseDefinition item) => new { item.OutcomeMove, item.OutcomeTitleKey, item.OutcomeSummaryKey, item.TimelineKeys, item.LessonKeys };
    private static void ValidateText(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length < 10 || value.Length > 2000) throw new ArgumentException($"{name} must contain 10 to 2000 characters");
    }
    private static int Score(CreateLearningAttemptRequest request)
    {
        static int TextScore(string text, int target, int weight) => Math.Min(weight, (int)Math.Round((decimal)text.Trim().Length / target * weight));
        return Math.Clamp(5 + 5 + TextScore(request.Thesis, 40, 25) + TextScore(request.ExpectationGap, 30, 25) + TextScore(request.PrimaryRisk, 25, 20) + TextScore(request.Invalidation, 25, 20), 0, 100);
    }
}
