using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Entities
{
    public class User : Entity
    {

        public string Email { get; private set; } = string.Empty;
        [System.Text.Json.Serialization.JsonIgnore]
        public string PasswordHash { get; private set; } = string.Empty;
        public string FullName { get; private set; } = string.Empty;
        public bool IsActive { get; private set; } = true;



        public static User Create(string email, string passwordHash, string fullName) { 
        
            var user = new User() { 
                    Email = email,
                    PasswordHash = passwordHash,
                    FullName = fullName,
                    IsActive = true
            };


            return user;
        }

    }
}
