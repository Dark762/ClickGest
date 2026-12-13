using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Common;
using ClickGest.Shared.Results;
using FluentValidation;
using MediatR;
using System.Text.Json;

namespace ClickGest.Application.Features.Customers.Commands
{
    public record CreateCustomerCommand(
        string FullName,
        string TaxId,
        string DocumentTypeId,
        string ContactEmail,
        string CommercialName,
        string UserFullName,
        string UserEmail,
        string Password,
        string TaxIdTenant,

        string? LegalName = null,
        string? Address = null,
        string CountryId = "ES"
    ) : IRequest<Result<Guid>>;

    public class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
    {
        public CreateCustomerValidator()
        {
            RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
            RuleFor(x => x.TaxId).NotEmpty().MaximumLength(20);
            RuleFor(x => x.DocumentTypeId).NotEmpty().MaximumLength(10);
            RuleFor(x => x.ContactEmail).NotEmpty().EmailAddress().MaximumLength(150);

            RuleFor(x => x.CommercialName).NotEmpty().MaximumLength(150);
            RuleFor(x => x.TaxIdTenant).NotEmpty().MaximumLength(20);
            RuleFor(x => x.CountryId).NotEmpty().Length(2);

            RuleFor(x => x.UserFullName).NotEmpty().MaximumLength(100);
            RuleFor(x => x.UserEmail).NotEmpty().EmailAddress().MaximumLength(150);
            RuleFor(x => x.Password).NotEmpty().MinimumLength(8).Must(value => value is not null && System.Text.Encoding.UTF8.GetByteCount(value) <= 72)
                .WithMessage("La contraseña debe tener al menos 8 caracteres.");
        }
    }

    public class CreateCustomerCommandHandler(IUnitOfWork _uow, IPasswordHasher hasher) : IRequestHandler<CreateCustomerCommand, Result<Guid>>
    {
        public async Task<Result<Guid>> Handle(CreateCustomerCommand request, CancellationToken cancellationToken)
        {
            if (await _uow.Customers.ExistsByTaxIdAsync(request.TaxId))
            {
                return Result<Guid>.Failure(CustomerErrors.AlreadyExists(request.TaxId));
            }

            if (await _uow.Customers.ExistsByContactEmailAsync(request.ContactEmail))
            {
                return Result<Guid>.Failure(CustomerErrors.ContactEmailAlreadyExists(request.ContactEmail));
            }

            if (await _uow.Users.ExistsByEmailAsync(request.UserEmail))
            {
                return Result<Guid>.Failure(UserErrors.EmailAlreadyExists(request.UserEmail));
            }

            await _uow.BeginTransactionAsync();

            try
            {
                var customer = Customer.Create(
                    request.FullName,
                    request.TaxId,
                    request.DocumentTypeId,
                    request.ContactEmail.Trim().ToLowerInvariant(),
                    null
                );

                var customerId = await _uow.Customers.AddAsync(customer, _uow.Transaction);

                var tenant = Tenant.Create(
                    customerId: customerId,
                    commercialName: request.CommercialName,
                    countryId: request.CountryId,
                    taxId: request.TaxIdTenant,
                    legalName: request.LegalName,
                    documentTypeId: request.DocumentTypeId,
                    address: request.Address
                );

                var tenantId = await _uow.Tenants.AddAsync(tenant, _uow.Transaction);

                var user = User.Create(
                    email: request.UserEmail.Trim().ToLowerInvariant(),
                    passwordHash: hasher.Hash(request.Password),
                    fullName: request.UserFullName
                );

                var userId = await _uow.Users.AddAsync(user, _uow.Transaction);

                var ownerRole = Role.Create(
                    tenantId,
                    RoleNames.Owner,
                    "Propietario de la empresa"
                );

                var roleId = await _uow.Roles.AddAsync(ownerRole, _uow.Transaction);
                await _uow.Roles.GrantOwnerPermissionsAsync(tenantId, roleId, _uow.Transaction);

                var tenantUser = new TenantUser
                {
                    TenantId = tenantId,
                    UserId = userId,
                    RoleId = roleId,
                    JoinedAt = DateTimeOffset.UtcNow
                };

                await _uow.TenantUsers.AddAsync(tenantUser, _uow.Transaction);

                await WriteAuditAsync(
                    tenantId,
                    userId,
                    "Customer",
                    customerId,
                    new
                    {
                        customer.Id,
                        customer.FullName,
                        customer.TaxId,
                        customer.DocumentTypeId,
                        customer.ContactEmail,
                        customer.PlanId,
                        customer.StatusId,
                        customer.TrialEndDate,
                        customer.IsActive
                    });

                await WriteAuditAsync(
                    tenantId,
                    userId,
                    "Tenant",
                    tenantId,
                    new
                    {
                        tenant.Id,
                        tenant.CustomerId,
                        tenant.CommercialName,
                        tenant.LegalName,
                        tenant.TaxId,
                        tenant.DocumentTypeId,
                        tenant.Address,
                        tenant.CountryId,
                        tenant.IsSubscriptionActive
                    });

                await WriteAuditAsync(
                    tenantId,
                    userId,
                    "User",
                    userId,
                    new
                    {
                        user.Id,
                        user.Email,
                        user.FullName,
                        user.IsActive
                    });

                await WriteAuditAsync(
                    tenantId,
                    userId,
                    "Role",
                    roleId,
                    new
                    {
                        ownerRole.Id,
                        ownerRole.TenantId,
                        ownerRole.Name
                    });

                await WriteAuditAsync(
                    tenantId,
                    userId,
                    "TenantUser",
                    userId,
                    new
                    {
                        tenantUser.TenantId,
                        tenantUser.UserId,
                        tenantUser.RoleId,
                        tenantUser.JoinedAt
                    });

                await _uow.CommitAsync();

                return Result<Guid>.Success(customerId);
            }
            catch
            {
                await _uow.RollbackAsync();
                throw;
            }
        }

        private async Task WriteAuditAsync(
            Guid tenantId,
            Guid userId,
            string entityName,
            Guid entityId,
            object values)
        {
            var log = AuditLog.Create(
                tenantId,
                userId,
                AuditActions.Create,
                entityName,
                entityId,
                null,
                JsonSerializer.Serialize(values));

            await _uow.AuditLogs.SaveAsync(log, _uow.Transaction);
        }
    }
}
