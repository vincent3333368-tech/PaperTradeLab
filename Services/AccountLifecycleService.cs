using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class AccountLifecycleService(AppStore store)
{
    public Task<bool> DeleteAsync(Guid userId, Guid accountId)
    {
        return store.WriteAsync(state =>
        {
            var account = state.Accounts.SingleOrDefault(x => x.Id == accountId && x.UserId == userId);
            if (account is null) return false;

            var principleIds = state.TradingPrinciples.Where(x => x.AccountId == accountId).Select(x => x.Id.ToString()).ToHashSet();
            var attemptIds = state.LearningCaseAttempts.Where(x => x.AccountId == accountId).Select(x => x.Id.ToString()).ToHashSet();

            state.Orders.RemoveAll(x => x.AccountId == accountId);
            state.Executions.RemoveAll(x => x.AccountId == accountId);
            state.Positions.RemoveAll(x => x.AccountId == accountId);
            state.Ledger.RemoveAll(x => x.AccountId == accountId);
            state.PortfolioSnapshots.RemoveAll(x => x.AccountId == accountId);
            state.TradeNotes.RemoveAll(x => x.AccountId == accountId);
            state.TradingPrinciples.RemoveAll(x => x.AccountId == accountId);
            state.LearningCaseAttempts.RemoveAll(x => x.AccountId == accountId);
            state.AuditLogs.RemoveAll(x =>
                (x.EntityType == "TRADING_PRINCIPLE" && x.EntityId is not null && principleIds.Contains(x.EntityId)) ||
                (x.EntityType == "LEARNING_CASE" && x.EntityId is not null && attemptIds.Contains(x.EntityId)) ||
                x.Detail == accountId.ToString());
            state.Accounts.Remove(account);

            state.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "ACCOUNT_DELETED",
                EntityType = "SIMULATION_ACCOUNT",
                EntityId = accountId.ToString()
            });
            if (state.AuditLogs.Count > 10_000)
                state.AuditLogs.RemoveRange(0, state.AuditLogs.Count - 10_000);

            return true;
        });
    }
}
