namespace ClickGest.Application.Features.Administration;

public sealed record MemberDto(Guid UserId, string Email, string FullName, Guid? RoleId, string? RoleName, bool IsBillingHolder, bool IsEligibleForOwnership, Guid[]? AdditionalRoleIds = null);

public sealed record InvitationDto(Guid Id, string Email, Guid? RoleId, string Status, DateTimeOffset ExpiresAt);

public enum InvitationIssue { None, Invalid, SubscriptionUnavailable, CapacityReached, AlreadyMember, AlreadyPending }

public sealed record InviteAttempt(InviteResult? Invitation, InvitationIssue Issue);

public sealed record InvitationPreviewResult(InvitationPreviewDto? Preview, InvitationIssue Issue);

public sealed record InviteResult(Guid Id, string Token, DateTimeOffset ExpiresAt);

public sealed record InvitationSentDto(Guid Id, DateTimeOffset ExpiresAt);

public sealed record InviteRequest(string Email, Guid RoleId);

public sealed record InvitationTokenRequest(string Token);

public sealed record InvitationPreviewDto(string Email, string CompanyName, string RoleName, bool RequiresNewAccount, bool RequiresName);

public sealed record AcceptSessionInviteRequest(string Token, string? FullName);

public sealed record AcceptInviteRequest(string Token, string Password, string? FullName);

public sealed record AssignRoleRequest(Guid RoleId);

public sealed record AssignRolesRequest(Guid PrimaryRoleId, Guid[] AdditionalRoleIds);
