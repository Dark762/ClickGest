using ClickGest.Application.Common;
using ClickGest.Application.Features.Administration;
using ClickGest.Application.Features.Auth.Login;
using ClickGest.Application.Features.Auth.Refresh;
using ClickGest.Application.Features.Tenants.Queries;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
using ClickGest.Shared.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Data;
using Xunit;

namespace ClickGest.Application.UnitTests;

public sealed class AuthHandlerTests
{
    private readonly Mock<IAdministrationStore> administration = new();
    private readonly Mock<IUnitOfWork> uow = new();
    private readonly Mock<IUserRepository> users = new();
    private readonly Mock<ITenantUserRepository> memberships = new();
    private readonly Mock<IUserSessionRepository> sessions = new();
    private readonly Mock<IRoleRepository> roles = new();
    private readonly Mock<IPasswordHasher> hasher = new();
    private readonly Mock<ITokenService> tokens = new();
    private readonly IConfiguration config = new ConfigurationBuilder().Build();

    public AuthHandlerTests()
    {
        uow.Setup(x => x.Users).Returns(users.Object);
        uow.Setup(x => x.TenantUsers).Returns(memberships.Object);
        uow.Setup(x => x.UserSessions).Returns(sessions.Object);
        uow.Setup(x => x.Roles).Returns(roles.Object);
    }

    [Fact]
    public async Task UnknownLoginUsesSameErrorAndNeverCreatesSession()
    {
        users.Setup(u => u.GetCredentialsByEmailAsync("unknown@example.com")).ReturnsAsync((UserCredentials?)null);
        hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);
        var handler = new LoginCommandHandler(uow.Object, hasher.Object, tokens.Object, TimeProvider.System, NullLogger<LoginCommandHandler>.Instance, config, administration.Object);
        var result = await handler.Handle(new LoginCommand("unknown@example.com", "fixture"), CancellationToken.None);
        Assert.Equal(AuthErrors.InvalidCredentials.Code, result.Error.Code);
        hasher.Verify(h => h.Verify(It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        sessions.Verify(s => s.AddAsync(It.IsAny<UserSession>(), It.IsAny<IDbTransaction?>()), Times.Never);
    }

    [Fact]
    public async Task LoginCannotSelectAnUnrelatedTenant()
    {
        var user = new UserCredentials(Guid.NewGuid(), "member@example.com", "fixture", "Member", true, true);
        users.Setup(u => u.GetCredentialsByEmailAsync(user.Email)).ReturnsAsync(user);
        hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        memberships.Setup(m => m.GetMembershipsByUserIdAsync(user.Id)).ReturnsAsync(new[] { new TenantMembership(Guid.NewGuid(), "A", Guid.NewGuid(), "Owner", true, true) });
        var handler = new LoginCommandHandler(uow.Object, hasher.Object, tokens.Object, TimeProvider.System, NullLogger<LoginCommandHandler>.Instance, config, administration.Object);
        var result = await handler.Handle(new LoginCommand(user.Email, "fixture", Guid.NewGuid()), CancellationToken.None);
        Assert.Equal(AuthErrors.TenantNotMember.Code, result.Error.Code);
        sessions.Verify(s => s.AddAsync(It.IsAny<UserSession>(), It.IsAny<IDbTransaction?>()), Times.Never);
    }

    [Fact]
    public async Task ReusedRefreshRevokesActiveSessionsWithoutIssuingAnother()
    {
        var user = Guid.NewGuid();
        tokens.Setup(t => t.HashRefreshToken(It.IsAny<string>())).Returns("fixture");
        sessions.Setup(s => s.GetByRefreshTokenHashAsync("fixture")).ReturnsAsync(new UserSession { Id = Guid.NewGuid(), UserId = user, RevokedAt = DateTimeOffset.UtcNow });
        sessions.Setup(s => s.RevokeAllActiveForUserAsync(user, It.IsAny<DateTimeOffset>(), null)).ReturnsAsync(1);
        var handler = new RefreshTokenCommandHandler(uow.Object, tokens.Object, TimeProvider.System, config, administration.Object);
        var result = await handler.Handle(new RefreshTokenCommand("reused"), CancellationToken.None);
        Assert.Equal(AuthErrors.InvalidRefreshToken.Code, result.Error.Code);
        sessions.Verify(s => s.RevokeAllActiveForUserAsync(user, It.IsAny<DateTimeOffset>(), null), Times.Once);
        sessions.Verify(s => s.AddAsync(It.IsAny<UserSession>(), It.IsAny<IDbTransaction?>()), Times.Never);
    }

    [Fact]
    public async Task TenantQueryRejectsResolvedMembershipWithoutPermission()
    {
        var context = new Mock<ITenantContext>();
        context.SetupGet(c => c.IsResolved).Returns(true);
        context.SetupGet(c => c.TenantId).Returns(Guid.NewGuid());
        context.SetupGet(c => c.Permissions).Returns(Array.Empty<string>());
        var handler = new GetTenantRolesQueryHandler(context.Object, roles.Object);
        var result = await handler.Handle(new GetTenantRolesQuery(), CancellationToken.None);
        Assert.True(result.IsFailure);
        roles.Verify(r => r.GetAllForTenantAsync(It.IsAny<Guid>()), Times.Never);
    }
}
