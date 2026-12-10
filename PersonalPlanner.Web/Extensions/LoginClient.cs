using System.IO.Compression;
using System.Net;
using MaxMind.Db;
using PersonalPlanner.Infrastructure.Authentication;

namespace PersonalPlanner.Web.Extensions;

public sealed class LoginClient(ILogger<LoginClient> log) : IDisposable
{
    private readonly Lazy<Reader?> database = new(() => OpenDatabase(log));

    public LoginMetadata Describe(HttpContext context) => new(
        Device(context.Request.Headers.UserAgent.ToString()),
        Location(context.Connection.RemoteIpAddress));

    private static string Device(string agent)
    {
        if (string.IsNullOrWhiteSpace(agent)) return "Chưa xác định thiết bị";
        bool Has(string part) => agent.Contains(part, StringComparison.OrdinalIgnoreCase);
        var platform = Has("iPhone") ? "iPhone"
            : Has("iPad") ? "iPad"
            : Has("Android") ? Has("Mobile") ? "Điện thoại Android" : "Máy tính bảng Android"
            : Has("Windows") ? "Windows"
            : Has("Macintosh") ? "Mac"
            : Has("CrOS") ? "ChromeOS"
            : Has("Linux") ? "Linux"
            : "Thiết bị không xác định";
        var browser = Has("Edg/") || Has("EdgiOS/") || Has("EdgA/") ? "Edge"
            : Has("OPR/") || Has("Opera") ? "Opera"
            : Has("SamsungBrowser/") ? "Samsung Internet"
            : Has("Firefox/") || Has("FxiOS/") ? "Firefox"
            : Has("Chrome/") || Has("CriOS/") ? "Chrome"
            : Has("Safari/") && Has("Version/") ? "Safari"
            : null;
        return browser == null ? platform : $"{platform} · {browser}";
    }

    private string? Location(IPAddress? address)
    {
        if (address == null) return null;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IsLocal(address)) return "Mạng nội bộ";
        try
        {
            var country = database.Value?.Find<CountryRecord>(address)?.Country;
            if (country?.Code == "VN") return "Việt Nam";
            var name = country?.Names?.GetValueOrDefault("en");
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 160 ? name : null;
        }
        catch (InvalidDatabaseException)
        {
            log.LogWarning("The embedded login location database could not read a record.");
            return null;
        }
    }

    private static bool IsLocal(IPAddress address)
    {
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal) return true;
        return address.GetAddressBytes() is [10, _, _, _] or [192, 168, _, _]
            or [172, >= 16 and <= 31, _, _] or [169, 254, _, _] or [100, >= 64 and <= 127, _, _];
    }

    private static Reader? OpenDatabase(ILogger log)
    {
        try
        {
            using var compressed = typeof(LoginClient).Assembly.GetManifestResourceStream("Planner.LoginCountryDb")
                ?? throw new InvalidOperationException("Missing embedded country database.");
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            return new Reader(gzip);
        }
        catch (Exception ex) when (ex is IOException or InvalidDatabaseException or InvalidOperationException or NotSupportedException)
        {
            log.LogWarning("The embedded login location database could not be opened ({ExceptionType}).", ex.GetType().Name);
            return null;
        }
    }

    public void Dispose()
    {
        if (database.IsValueCreated) database.Value?.Dispose();
    }

    internal sealed class CountryRecord
    {
        [MapKey("country")] public CountryData? Country { get; init; }
    }

    internal sealed class CountryData
    {
        [MapKey("iso_code")] public string? Code { get; init; }
        [MapKey("names")] public Dictionary<string, string>? Names { get; init; }
    }
}
