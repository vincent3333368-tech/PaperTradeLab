using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using PaperTradeLab.Models;
using PaperTradeLab.Services;

var root = Path.Combine(Path.GetTempPath(), "PaperTradeLab-AccountDeletionSmoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var store = new AppStore(new TestEnvironment(root));
var lifecycle = new AccountLifecycleService(store);
var userId = Guid.NewGuid();
var accountId = Guid.NewGuid();
var principleId = Guid.NewGuid();
var attemptId = Guid.NewGuid();

await store.WriteAsync(state =>
{
    state.Users.Add(new User { Id=userId,Email="smoke@example.test",DisplayName="Smoke",PasswordHash="x",PasswordSalt="x" });
    state.Accounts.Add(new SimulationAccount { Id=accountId,UserId=userId,Name="Delete Me",BaseCurrency="CNY",InitialCash=100000,Cash=90000 });
    state.Orders.Add(new Order { AccountId=accountId,InstrumentId="US:AAPL",Side="BUY",Type="MARKET",Quantity=1 });
    state.Executions.Add(new Execution { AccountId=accountId,OrderId=Guid.NewGuid(),InstrumentId="US:AAPL",Side="BUY",Quantity=1,Price=100,FeeInBaseCurrency=1,FxRateToBase=7.2m });
    state.Positions.Add(new Position { AccountId=accountId,InstrumentId="US:AAPL",Quantity=1,AverageCost=100 });
    state.Ledger.Add(new LedgerEntry { AccountId=accountId,Type="BUY",Amount=-721,Currency="CNY" });
    state.PortfolioSnapshots.Add(new PortfolioSnapshot { AccountId=accountId,Cash=90000,MarketValue=720,TotalEquity=90720 });
    state.TradeNotes.Add(new TradeNote { AccountId=accountId,UserId=userId,InstrumentId="US:AAPL",Thesis="Delete",Emotion="CALM" });
    state.TradingPrinciples.Add(new TradingPrinciple { Id=principleId,AccountId=accountId,UserId=userId,Code="MAX_DAILY_TRADES",Threshold=5 });
    state.LearningCaseAttempts.Add(new LearningCaseAttempt { Id=attemptId,AccountId=accountId,UserId=userId,CaseCode="META_Q4_2021",Decision="WAIT",Confidence=3,Thesis="Delete",ExpectationGap="Delete",PrimaryRisk="Delete",Invalidation="Delete" });
    state.AuditLogs.Add(new AuditLog { UserId=userId,Action="PRINCIPLE_CREATE",EntityType="TRADING_PRINCIPLE",EntityId=principleId.ToString(),Detail="deleted-account-data" });
    state.AuditLogs.Add(new AuditLog { UserId=userId,Action="LEARNING_DECISION_LOCK",EntityType="LEARNING_CASE",EntityId=attemptId.ToString(),Detail="deleted-account-data" });
    state.AuditLogs.Add(new AuditLog { UserId=userId,Action="UNRELATED",EntityType="USER",EntityId=userId.ToString() });
    return true;
});

if (!await lifecycle.DeleteAsync(userId, accountId)) throw new Exception("Owned account was not deleted.");
var s = store.State;
Assert(!s.Accounts.Any(x => x.Id == accountId), "account");
Assert(!s.Orders.Any(x => x.AccountId == accountId), "orders");
Assert(!s.Executions.Any(x => x.AccountId == accountId), "executions");
Assert(!s.Positions.Any(x => x.AccountId == accountId), "positions");
Assert(!s.Ledger.Any(x => x.AccountId == accountId), "ledger");
Assert(!s.PortfolioSnapshots.Any(x => x.AccountId == accountId), "snapshots");
Assert(!s.TradeNotes.Any(x => x.AccountId == accountId), "trade notes");
Assert(!s.TradingPrinciples.Any(x => x.AccountId == accountId), "principles");
Assert(!s.LearningCaseAttempts.Any(x => x.AccountId == accountId), "learning attempts");
Assert(!s.AuditLogs.Any(x => x.EntityId == principleId.ToString() || x.EntityId == attemptId.ToString()), "account-related audit content");
Assert(s.AuditLogs.Count(x => x.Action == "ACCOUNT_DELETED" && x.EntityId == accountId.ToString()) == 1, "deletion audit");
Assert(s.AuditLogs.Count(x => x.Action == "UNRELATED") == 1, "unrelated audit preservation");
if (await lifecycle.DeleteAsync(Guid.NewGuid(), accountId)) throw new Exception("A non-owner deleted an account.");

Console.WriteLine("PASS: account deletion cascade, ownership check and deletion audit verified.");

static void Assert(bool condition, string area)
{
    if (!condition) throw new Exception("Deletion assertion failed: " + area);
}

file sealed class TestEnvironment(string root) : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "AccountDeletionSmoke";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = root;
    public string EnvironmentName { get; set; } = "Testing";
    public string ContentRootPath { get; set; } = root;
    public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(root);
}
