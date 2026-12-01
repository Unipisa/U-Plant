using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace UPlant.Services;

/// <summary>Stores short-lived, single-use approvals issued by the web portal.</summary>
public sealed class MobileLoginApprovals : IDisposable
{
    public const string SessionScheme = "UPlant.Mobile";
    private readonly MemoryCache _approvals = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly object _gate = new();

    public static bool IsValidKey(string key) =>
        key is { Length: 43 } && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public bool Approve(string challenge, Guid userId)
    {
        lock (_gate)
        {
            if (!_approvals.TryGetValue<Approval>(challenge, out var approval))
            {
                approval = new Approval(userId);
                _approvals.Set(challenge, approval,
                    new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(3)));
            }

            return _approvals.TryGetValue(challenge, out _) && approval.UserId == userId && !approval.Redeemed;
        }
    }

    public Guid? Redeem(string verifier)
    {
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        lock (_gate)
        {
            if (!_approvals.TryGetValue<Approval>(challenge, out var approval) || approval.Redeemed)
            {
                return null;
            }

            approval.Redeemed = true;
            return approval.UserId;
        }
    }

    public void Dispose() => _approvals.Dispose();

    private sealed record Approval(Guid UserId)
    {
        public bool Redeemed { get; set; }
    }
}
