using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace UPlant.Services;

public sealed class DymoPrintTickets : IDisposable
{
    private readonly MemoryCache _tickets = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly object _gate = new();

    public string Issue(DymoTicketLabel label)
    {
        var code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        _tickets.Set(code, label, new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(1)));
        return code;
    }

    public DymoTicketLabel Redeem(string code)
    {
        if (code is not { Length: 43 } || !code.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return null;

        lock (_gate)
        {
            if (!_tickets.TryGetValue<DymoTicketLabel>(code, out var label)) return null;
            _tickets.Remove(code);
            return label;
        }
    }

    public void Dispose() => _tickets.Dispose();
}

public sealed record DymoTicketLabel(string Name, string Ipen, string Number, string Url, int Copies = 1,
    bool AllowPrinterSelection = false, string Format = null)
{
    public const string Individual19 = "individual-19";
    public const string Individual12 = "individual-12";
    public const string Seed12 = "seed-12";
    public const string Seed12Qr = "seed-12-qr";
}
