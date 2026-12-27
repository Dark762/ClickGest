using ClickGest.Infrastructure.Security;
using Xunit;

namespace ClickGest.Infrastructure.IntegrationTests;

public sealed class RecoveryLinkTests
{
    [Fact]
    public void RecoveryLinkUsesConfiguredWebOriginAndFragment()
    {
        var token = new string('A', 64);
        var link = SmtpAccountTokenDelivery.BuildResetLink("https://localhost:7226", token);
        Assert.Equal("https://localhost:7226/account/reset", link.GetLeftPart(UriPartial.Path));
        Assert.Equal("", link.Query);
        Assert.Equal("#token=" + token, link.Fragment);
    }

    [Fact]
    public void InvitationLinkUsesConfiguredWebOriginAndFragment()
    {
        var token = new string('B', 64);
        var link = SmtpAccountTokenDelivery.BuildInvitationLink("https://localhost:7226", token);
        Assert.Equal("https://localhost:7226/invitations/accept", link.GetLeftPart(UriPartial.Path));
        Assert.Equal("", link.Query);
        Assert.Equal("#token=" + token, link.Fragment);
        Assert.Throws<ArgumentException>(() => SmtpAccountTokenDelivery.BuildInvitationLink("https://localhost:7226", "invalid"));
        Assert.Throws<InvalidOperationException>(() => SmtpAccountTokenDelivery.BuildInvitationLink("http://localhost:7226", token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://localhost:7226")]
    [InlineData("https://user:password@example.com")]
    [InlineData("https://example.com?next=evil")]
    [InlineData("https://example.com#fragment")]
    public void RecoveryLinkRejectsUnsafeConfiguration(string url)
    {
        Assert.Throws<InvalidOperationException>(() => SmtpAccountTokenDelivery.BuildResetLink(url, new string('A', 64)));
    }

    [Fact]
    public void RecoveryLinkRejectsMalformedToken()
    {
        Assert.Throws<ArgumentException>(() => SmtpAccountTokenDelivery.BuildResetLink("https://localhost:7226", "invalid"));
    }
}
