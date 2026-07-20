using System.Collections.Concurrent;
using System.Security.Cryptography;
using PaperTradeLab.Models;

namespace PaperTradeLab.Services;

public sealed class AuthService(AppStore store)
{
    private readonly ConcurrentDictionary<string, Guid> _sessions = new();

    public static (string Hash, string Salt) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 210_000, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool Verify(string password, User user)
    {
        var expected = Convert.FromBase64String(user.PasswordHash);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(user.PasswordSalt), 210_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public string CreateSession(Guid userId)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _sessions[token] = userId;
        return token;
    }

    public User? CurrentUser(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue("papertrade_session", out var token)) return null;
        return _sessions.TryGetValue(token, out var id) ? store.State.Users.SingleOrDefault(x => x.Id == id) : null;
    }

    public void Logout(HttpContext context)
    {
        if (context.Request.Cookies.TryGetValue("papertrade_session", out var token)) _sessions.TryRemove(token, out _);
    }
}
