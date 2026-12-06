using Marketplace.Infrastructure.ExternalServices;

namespace Marketplace.UnitTests.Infrastructure;

public sealed class AzureEmailSenderTests
{
    [Theory]
    [InlineData("sparkle-owner@sandbox.example", true)]
    [InlineData("someone@EXAMPLE.com", true)]
    [InlineData("e2e-abc@test.example ", true)]
    [InlineData("user@mail.test", true)]
    [InlineData("user@nothing.invalid", true)]
    [InlineData("user@localhost", true)]
    [InlineData("person@gmail.com", false)]
    [InlineData("person@example.co.uk", false)]
    [InlineData("person@myexample.com", false)]
    [InlineData("person@contest.org", false)]
    public void Reserved_test_domains_are_never_mailed_and_real_ones_are(string address, bool undeliverable) =>
        Assert.Equal(undeliverable, AzureEmailSender.IsUndeliverable(address));
}
