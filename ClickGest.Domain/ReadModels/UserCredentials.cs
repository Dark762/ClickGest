namespace ClickGest.Domain.ReadModels
{
    /// <summary>
    /// Minimal credential projection used by the authentication flow. Keeping it
    /// separate from the <c>User</c> entity avoids exposing the password hash through
    /// generic repository reads.
    /// </summary>
    public sealed record UserCredentials(
        Guid Id,
        string Email,
        string PasswordHash,
        string FullName,
        bool IsActive, bool EmailVerified = false);
}
