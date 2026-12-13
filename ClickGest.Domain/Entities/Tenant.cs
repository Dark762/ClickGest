using ClickGest.Domain.Events;
using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Domain.Entities
{
    public class Tenant: Entity
    {
        public Guid CustomerId { get; private set; }
        public string CommercialName { get; private set; } = string.Empty;
        public string? LegalName { get; private set; }
        public string? TaxId { get; private set; }
        public string? DocumentTypeId { get; set; }
        public string? Address { get; private set; }
        public string? PostalCode { get; private set; }

        public string CountryId { get; private set; } = "ES";
        public string? StateId { get; private set; }
        public string? CityId { get; private set; }

        public bool IsSubscriptionActive { get; private set; }

       
        private Tenant() { }

        public static Tenant Create(
            Guid customerId,
            string commercialName,
            string countryId = "ES",
            string? taxId = null,
            string? legalName = null,
            string? documentTypeId = null,
            string? address = null,
            string? postalCode = null,
            string? stateId = null,
            string? cityId = null)
        {
            var tenant = new Tenant
            {
                CustomerId = customerId,
                CommercialName = commercialName,
                CountryId = countryId,
                TaxId = taxId,
                LegalName = legalName,
                DocumentTypeId = documentTypeId,
                Address = address,
                PostalCode = postalCode,
                StateId = stateId,
                CityId = cityId,
                IsSubscriptionActive = true
            };

            tenant.AddDomainEvent(new TenantCreateEvent(tenant));

            return tenant;
        }

        public void UpdateSubscriptionStatus(bool isActive)
        {
            IsSubscriptionActive = isActive;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}
