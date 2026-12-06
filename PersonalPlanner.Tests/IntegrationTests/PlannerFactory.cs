using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PersonalPlanner.Infrastructure.Data;

namespace PersonalPlanner.Tests.IntegrationTests;

public sealed class PlannerFactory : WebApplicationFactory<Program>
{
    private readonly string _database = $"PersonalPlannerTest_{Guid.NewGuid():N}";
    private readonly string _server = Environment.GetEnvironmentVariable("PERSONALPLANNER_TEST_SQL") ??
        "Server=.;Integrated Security=True;TrustServerCertificate=True";
    public string SigningKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    public string AdminPassword { get; } = $"aB7{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connection = new SqlConnectionStringBuilder(_server) { InitialCatalog = _database };
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connection.ConnectionString,
            ["Database:MigrateOnStartup"] = "true",
            ["Jwt:SigningKey"] = SigningKey,
            ["Ai:Provider"] = "Mock",
            ["Ai:MaxRequestsPerUserPerDay"] = "1",
            ["BootstrapAdmin:Username"] = "testadmin",
            ["BootstrapAdmin:Email"] = "testadmin@example.com",
            ["BootstrapAdmin:Password"] = AdminPassword
        }));
    }

    public HttpClient Client(bool cookies = false) => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = cookies
    });

    public override async ValueTask DisposeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlannerDb>();
        if (db.Database.GetDbConnection().Database == _database)
            await db.Database.EnsureDeletedAsync();
        await base.DisposeAsync();
    }
}
