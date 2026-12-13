using ClickGest.Domain.Entities;
using ClickGest.Domain.ReadModels;
using ClickGest.Shared.Abstractions;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface IUserRepository : IGenericRepository<User>
    {
        Task<bool> ExistsByEmailAsync(string email);
        Task<UserCredentials?> GetCredentialsByEmailAsync(string email);
        Task<UserCredentials?> GetCredentialsByIdAsync(Guid id);
    }
}
