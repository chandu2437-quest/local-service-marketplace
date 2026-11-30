using Marketplace.Modules.Identity.BusinessObjects;

namespace Marketplace.UnitTests.Identity;

public sealed class PasswordRulesTests
{
    private static IReadOnlyList<string> Problems(string? password, string? email = "erin@example.com", string? name = "Erin Example") =>
        PasswordRules.Problems(password, email, name);

    [Theory]
    [InlineData("correct horse battery staple")]
    [InlineData("Tr0ub4dor&3-plus-more")]
    [InlineData("violet-kettle-harbour-92")]
    [InlineData("mXq7!vRt2#Lp9z")]
    [InlineData("Sample-accounts-only-2026")] // the development sample password
    public void Strong_passwords_are_accepted(string password) => Assert.Empty(Problems(password));

    [Fact]
    public void Missing_password_is_reported() => Assert.Equal(["Enter a password."], Problems(""));

    [Fact]
    public void Length_and_variety_are_reported_together()
    {
        var problems = Problems("aaa");
        Assert.Contains("Use at least 12 characters.", problems);
        Assert.Contains("Use at least 4 different characters.", problems);
        Assert.Contains("Use 128 characters or fewer.", Problems(new string('x', 60) + new string('y', 60) + "abcdefghi"));
    }

    [Theory]
    [InlineData("password1234")]
    [InlineData("Password1234!")]
    [InlineData("P@ssw0rd123456")]
    [InlineData("passw0rd9999")]
    [InlineData("2024welcome2024")]
    [InlineData("qwertyuiop12")]
    [InlineData("QWERTYUIOPAS")]
    [InlineData("abcdefghijkl")]
    [InlineData("123456789012")]
    [InlineData("098765432109")]
    [InlineData("abcdabcdabcd")]
    [InlineData("p@$$word2026!")]
    [InlineData("12341234123412")]
    [InlineData("passwordpassword")]
    [InlineData("passwordqwerty")]
    [InlineData("iloveyou123456")]
    [InlineData("administrator1")]
    [InlineData("localservices1")]
    public void Common_and_patterned_passwords_are_refused(string password) =>
        Assert.Equal([PasswordRules.TooGuessable], Problems(password));

    [Theory]
    [InlineData("erin@example.com")]          // the email itself
    [InlineData("erin-2026-secret")]          // the part before the @
    [InlineData("my-name-is-EXAMPLE-77")]     // a word from the name
    public void Passwords_containing_the_email_or_name_are_refused(string password) =>
        Assert.Equal([PasswordRules.ContainsPersonalDetail], Problems(password));

    [Fact]
    public void Very_short_names_and_email_parts_are_not_treated_as_personal_details() =>
        Assert.Empty(Problems("violet-kettle-harbour-92", "vi@example.org", "Vi Ok"));
}

public sealed class DisplayNameRulesTests
{
    [Theory]
    [InlineData("Erin Example")]
    [InlineData("José Ñandú")]
    [InlineData("O'Brien-Smith Jr.")]
    [InlineData("  Pat  ")]
    public void Ordinary_names_are_accepted(string name) => Assert.Null(DisplayNameRules.Problem(name));

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("12345")]
    [InlineData("Pat\u0007Bell")]
    public void Empty_or_unusual_names_are_refused(string? name) => Assert.NotNull(DisplayNameRules.Problem(name));

    [Fact]
    public void Overlong_names_are_refused() => Assert.NotNull(DisplayNameRules.Problem(new string('a', 201)));
}
