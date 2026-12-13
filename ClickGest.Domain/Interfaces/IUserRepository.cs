using ClickGest.Domain.Entities;
using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Domain.Interfaces
{
    public interface IUserRepository : IGenericRepository<User>
    {
        Task<bool> ExistsByEmailAsync(string email);
    }
}
