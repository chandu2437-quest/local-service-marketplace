using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;

namespace Marketplace.IntegrationTests;

public sealed class HostStartupTests
{
    private static WebApplicationFactory<Program> Factory(string environment, params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
        });

    [Fact]
    public async Task Host_starts_and_reports_healthy_in_development()
    {
        await using var factory = Factory("Development");
        var response = await factory.CreateClient().GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void Host_refuses_to_start_when_a_deploy_supplied_setting_is_missing()
    {
        // Production files deliberately omit the connection string and the authority.
        using var factory = Factory("Production");
        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        var failures = (error as AggregateException)?.InnerExceptions ?? [error];
        Assert.All(failures, failure => Assert.IsType<OptionsValidationException>(failure));
        Assert.Contains(failures, failure => failure.Message.Contains("ConnectionString"));
        Assert.Contains(failures, failure => failure.Message.Contains("Authority"));
    }

    [Fact]
    public async Task Host_starts_in_production_once_deploy_settings_are_supplied()
    {
        await using var factory = Factory("Production",
            ("Database:ConnectionString", "Server=unused;Database=unused"),
            ("Auth:Authority", "https://login.example.test/"));
        var response = await factory.CreateClient().GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
