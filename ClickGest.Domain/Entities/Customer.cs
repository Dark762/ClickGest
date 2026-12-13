using ClickGest.Domain.Constants;
using ClickGest.Domain.Events;
using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Entities
{
    public class Customer : Entity
    {
        public string FullName { get; set; } = string.Empty;
        public string TaxId { get; set; } = string.Empty;
        public string DocumentTypeId { get; set; } = null!;
        public string ContactEmail { get; set; } = string.Empty;
        public string? StripeCustomerId { get; set; }
        public string PlanId { get; set; } = SubscriptionPlans.Trial;
        public string StatusId { get; set; } = SubscriptionStatuses.Trialing;
        public DateTime? SubscriptionEndDate { get; set; }
        public DateTime? TrialEndDate { get; set; }
        public bool IsActive { get; set; } = true;

        
        private Customer() { }

        
        public static Customer Create(string fullName, string taxId, string documentTypeId, string email, Guid? userId)
        {
            var customer = new Customer
            {
                FullName = fullName,
                TaxId = taxId,
                DocumentTypeId = documentTypeId,
                ContactEmail = email,
                PlanId = SubscriptionPlans.Trial,
                StatusId = SubscriptionStatuses.Trialing,
                TrialEndDate = DateTime.UtcNow.AddDays(14),
                IsActive = true
            };

            customer.AddDomainEvent(new CustomerCreatedEvent(customer, userId));

            return customer;
        }
    }
}
