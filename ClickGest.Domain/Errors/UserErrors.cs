using ClickGest.Shared.Results;

namespace ClickGest.Domain.Errors
{
    public static class UserErrors
    {
        public static Error EmailAlreadyExists(string email) =>
            new Error("User.EmailAlreadyExists", $"El usuario con email {email} ya está registrado.", ErrorType.Conflict);
    }
}
