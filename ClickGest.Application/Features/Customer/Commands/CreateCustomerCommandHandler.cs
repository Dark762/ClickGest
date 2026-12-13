using ClickGest.Application.Common;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Results;
using ClickGest.Shared.Services;
using FluentValidation;
using MediatR;
using System;
using System.Collections.Generic;
using System.Text;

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
            RuleFor(x => x.ContactEmail).NotEmpty().EmailAddress();


            RuleFor(x => x.CommercialName).NotEmpty().MaximumLength(150);
            RuleFor(x => x.CountryId).NotEmpty().Length(2);

            RuleFor(x => x.UserEmail).NotEmpty().EmailAddress();
            RuleFor(x => x.Password).NotEmpty().MinimumLength(8)
                .WithMessage("La contraseña debe tener al menos 8 caracteres.");
        }
    }

    public class CreateCustomerCommandHandler(IUnitOfWork _uow, IPasswordHasher hasher) : IRequestHandler<CreateCustomerCommand, Result<Guid>>
    {


        public async Task<Result<Guid>> Handle(CreateCustomerCommand request, CancellationToken cancellationToken)
        {
            bool exists = await _uow.Customers.ExistsByTaxIdAsync(request.TaxId);

            if (exists)
            {
                return Result<Guid>.Failure(CustomerErrors.AlreadyExists(request.TaxId));
            }

            await _uow.BeginTransactionAsync();


            try
            {

                var customer = Customer.Create(
                    request.FullName,
                    request.TaxId,
                    request.DocumentTypeId,
                    request.ContactEmail,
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
                        email: request.UserEmail,
                        passwordHash: hasher.Hash(request.Password),
                        fullName : request.UserFullName
                    );

                var userId = await _uow.Users.AddAsync(user, _uow.Transaction);

                var tenantUser = new TenantUser
                {
                    TenantId = tenantId,
                    UserId = userId,
                    JoinedAt = DateTimeOffset.UtcNow
                };

                await _uow.TenantUsers.AddAsync(tenantUser, _uow.Transaction);

                await _uow.CommitAsync();

                return Result<Guid>.Success(customer.Id);
            }
            catch
            {
                await _uow.RollbackAsync();
                throw;
            }
        }
    }
}
