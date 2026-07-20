using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class AuditService(AppStore store)
{
    public Task<AuditLog> WriteAsync(Guid? userId, string action, string entityType, string? entityId = null, string? detail = null)
    {
        var log = new AuditLog { UserId=userId, Action=action, EntityType=entityType, EntityId=entityId, Detail=detail };
        return store.WriteAsync(s => { s.AuditLogs.Add(log); if(s.AuditLogs.Count>10_000)s.AuditLogs.RemoveRange(0,s.AuditLogs.Count-10_000); return log; });
    }
}
