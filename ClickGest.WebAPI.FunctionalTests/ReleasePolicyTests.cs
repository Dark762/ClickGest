using App.Shared.Services;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class ReleasePolicyTests
{
    [Theory]
    [InlineData("1.0", "1.0.0")]
    [InlineData("1.2.3.0", "1.2.3")]
    [InlineData("1.2.3.4", null)]
    [InlineData("2.0.0-rc", null)]
    [InlineData("65536.0.0", null)]
    public void NormalizesOnlySupportedVersion(string input,string? expected)
        => Assert.Equal(expected,ReleasePolicy.Normalize(input));

    [Theory]
    [InlineData("1.2.9", "required")]
    [InlineData("1.3.0", "available")]
    [InlineData("1.9.9", "available")]
    [InlineData("1.10.0", "current")]
    [InlineData("2.0.0", "current")]
    public void ComparesVersionsNumerically(string installed,string expected)
    {
        var release=new ReleaseInfo{Version="1.10.0",MinimumVersion="1.3.0"};
        Assert.Equal(expected,ReleasePolicy.Status(installed,release));
    }

    [Theory]
    [InlineData("windows","stable","1.2.0","1.1.0",true)]
    [InlineData("windows","stable","1.2.0","2.0.0",false)]
    [InlineData("android","qa","1.2.0","1.1.0",false)]
    [InlineData("web","stable","1.2.0","1.1.0",false)]
    [InlineData("android","qa","1.2.0","0.0.0",true)]
    [InlineData("windows","stable","1.2","0.0.0",false)]
    [InlineData("ios","stable","1.2.0","0.0.0",false)]
    public void PublicationValidation(string platform,string channel,string version,string minimum,bool valid)
        => Assert.Equal(valid,ReleasePolicy.ValidPublication(new(platform,channel,version,minimum,"Novedades")));

    [Fact]
    public void NoPolicyOrNoUpdateDestinationNeverRequiresLockout()
    {
        Assert.Equal("unknown",ReleasePolicy.Status("1.0.0",new ReleaseInfo()));
        Assert.False(new ClientReleaseIdentity("windows","stable","1.0.0").CanRequireUpdate);
        Assert.False(new ClientReleaseIdentity("android","qa","1.0.0",()=>Task.FromResult(true)).CanRequireUpdate);
        Assert.True(new ClientReleaseIdentity("windows","stable","1.0.0",()=>Task.FromResult(true)).CanRequireUpdate);
    }
}
