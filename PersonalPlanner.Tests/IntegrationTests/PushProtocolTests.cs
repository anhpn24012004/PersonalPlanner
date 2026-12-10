using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalPlanner.Domain.Entities;
using PersonalPlanner.Web.Notifications;
using Xunit;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class PushProtocolTests
{
    [Fact]
    public async Task Push_uses_standard_encryption_and_reports_expired_failed_and_accepted_deliveries()
    {
        using var vapid = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var serverKey = vapid.ExportParameters(true);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Push:PublicKey"] = ExportPublic(serverKey), ["Push:PrivateKey"] = WebEncoders.Base64UrlEncode(serverKey.D!),
            ["Push:Subject"] = "mailto:planner-test@example.com"
        }).Build();
        using var transport = new PushTransport();
        var service = new BrowserPush(configuration, transport, NullLogger<BrowserPush>.Instance);
        var device = new PlannerPushSubscription { Endpoint = "https://web.push.apple.com/mock-endpoint",
            PublicKey = ExportPublic(browser.ExportParameters(false)), AuthSecret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)) };

        transport.Status = HttpStatusCode.Created;
        Assert.Equal(PushResult.Delivered, await service.SendAsync(device, "planner-test", true, CancellationToken.None));
        Assert.Equal("vapid", transport.Authorization);
        Assert.Equal("aes128gcm", transport.Encoding);
        Assert.True(transport.HasBody);

        transport.Status = HttpStatusCode.Gone;
        Assert.Equal(PushResult.Expired, await service.SendAsync(device, "planner-test", true, CancellationToken.None));
        transport.Status = HttpStatusCode.ServiceUnavailable;
        Assert.Equal(PushResult.Unavailable, await service.SendAsync(device, "planner-test", true, CancellationToken.None));
        Assert.False(BrowserPush.ValidEndpoint("https://web.push.apple.com.example.net/untrusted"));
        Assert.False(BrowserPush.ValidEndpoint("http://web.push.apple.com/untrusted"));
    }

    private static string ExportPublic(ECParameters key) => WebEncoders.Base64UrlEncode([4, .. key.Q.X!, .. key.Q.Y!]);

    private sealed class PushTransport : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status { get; set; }
        public string? Authorization { get; private set; }
        public string? Encoding { get; private set; }
        public bool HasBody { get; private set; }

        public HttpClient CreateClient(string name) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.Scheme;
            Encoding = request.Content?.Headers.ContentEncoding.SingleOrDefault();
            HasBody = request.Content != null && (await request.Content.ReadAsByteArrayAsync(cancellationToken)).Length > 0;
            return new HttpResponseMessage(Status) { Content = new StringContent("") };
        }
    }
}
