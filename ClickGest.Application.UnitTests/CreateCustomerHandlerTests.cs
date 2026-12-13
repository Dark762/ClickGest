using ClickGest.Application.Features.Customers.Commands;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Common;
using FluentAssertions;
using Moq;
using System.Data;
using Xunit;

namespace ClickGest.Application.UnitTests
{
    public class CreateCustomerHandlerTests
    {
        private readonly Mock<IUnitOfWork> _uowMock = new();
        private readonly Mock<IPasswordHasher> _hasherMock = new();
        private readonly Mock<ICustomerRepository> _customerRepoMock = new();
        private readonly Mock<ITenantRepository> _tenantRepoMock = new();
        private readonly Mock<IUserRepository> _userRepoMock = new();
        private readonly Mock<ITenantUserRepository> _tenantUserRepoMock = new();
        private readonly Mock<IRoleRepository> _roleRepoMock = new();
        private readonly Mock<IAuditLogRepository> _auditRepoMock = new();
        private readonly CreateCustomerCommandHandler _handler;

        public CreateCustomerHandlerTests()
        {
            _uowMock.Setup(u => u.Customers).Returns(_customerRepoMock.Object);
            _uowMock.Setup(u => u.Tenants).Returns(_tenantRepoMock.Object);
            _uowMock.Setup(u => u.Users).Returns(_userRepoMock.Object);
            _uowMock.Setup(u => u.TenantUsers).Returns(_tenantUserRepoMock.Object);
            _uowMock.Setup(u => u.Roles).Returns(_roleRepoMock.Object);
            _roleRepoMock.Setup(r => r.GrantOwnerPermissionsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<IDbTransaction?>())).Returns(Task.CompletedTask);
            _uowMock.Setup(u => u.AuditLogs).Returns(_auditRepoMock.Object);

            _customerRepoMock.Setup(r => r.ExistsByTaxIdAsync(It.IsAny<string>())).ReturnsAsync(false);
            _customerRepoMock.Setup(r => r.ExistsByContactEmailAsync(It.IsAny<string>())).ReturnsAsync(false);
            _userRepoMock.Setup(r => r.ExistsByEmailAsync(It.IsAny<string>())).ReturnsAsync(false);

            _tenantUserRepoMock
                .Setup(r => r.AddAsync(It.IsAny<TenantUser>(), It.IsAny<IDbTransaction?>()))
                .Returns(Task.CompletedTask);

            _auditRepoMock
                .Setup(r => r.SaveAsync(It.IsAny<AuditLog>(), It.IsAny<IDbTransaction?>()))
                .Returns(Task.CompletedTask);

            _uowMock.Setup(u => u.BeginTransactionAsync()).Returns(Task.CompletedTask);
            _uowMock.Setup(u => u.CommitAsync()).Returns(Task.CompletedTask);
            _uowMock.Setup(u => u.RollbackAsync()).Returns(Task.CompletedTask);

            _handler = new CreateCustomerCommandHandler(_uowMock.Object, _hasherMock.Object);
        }

        private static CreateCustomerCommand CreateCommand()
        {
            return new CreateCustomerCommand(
                FullName: "Test User",
                TaxId: "12345678Z",
                DocumentTypeId: "NIF",
                ContactEmail: "test@clickgest.com",
                CommercialName: "Test Company",
                UserFullName: "Admin User",
                UserEmail: "admin@test.com",
                Password: "Password123!",
                TaxIdTenant: "B12345678",
                LegalName: "Test Company SL",
                Address: "Calle Mayor 1",
                CountryId: "ES"
            );
        }

        private static void SetupHappyPath(
            Mock<ICustomerRepository> customerRepo,
            Mock<ITenantRepository> tenantRepo,
            Mock<IUserRepository> userRepo,
            Mock<IRoleRepository> roleRepo,
            Mock<IUnitOfWork> uow,
            Guid customerId,
            Guid tenantId,
            Guid userId,
            Guid roleId)
        {
            var transaction = new Mock<IDbTransaction>();
            uow.Setup(u => u.Transaction).Returns(transaction.Object);

            customerRepo
                .Setup(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction?>()))
                .ReturnsAsync(customerId);

            tenantRepo
                .Setup(r => r.AddAsync(It.IsAny<Tenant>(), It.IsAny<IDbTransaction?>()))
                .ReturnsAsync(tenantId);

            userRepo
                .Setup(r => r.AddAsync(It.IsAny<User>(), It.IsAny<IDbTransaction?>()))
                .ReturnsAsync(userId);

            roleRepo
                .Setup(r => r.AddAsync(It.IsAny<Role>(), It.IsAny<IDbTransaction?>()))
                .ReturnsAsync(roleId);
        }

        [Fact]
        public async Task Handle_Should_CreateCustomerTenantUserAndOwnerRole_When_DataIsValid()
        {
            // ARRANGE
            var command = CreateCommand();
            var customerId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var roleId = Guid.NewGuid();

            SetupHappyPath(_customerRepoMock, _tenantRepoMock, _userRepoMock, _roleRepoMock,
                _uowMock, customerId, tenantId, userId, roleId);

            _hasherMock.Setup(h => h.Hash(command.Password)).Returns("hashed_password");

            TenantUser? createdTenantUser = null;
            _tenantUserRepoMock
                .Setup(r => r.AddAsync(It.IsAny<TenantUser>(), It.IsAny<IDbTransaction?>()))
                .Callback<TenantUser, IDbTransaction?>((tenantUser, _) => createdTenantUser = tenantUser)
                .Returns(Task.CompletedTask);

            Role? createdRole = null;
            _roleRepoMock
                .Setup(r => r.AddAsync(It.IsAny<Role>(), It.IsAny<IDbTransaction?>()))
                .Callback<Role, IDbTransaction?>((role, _) => createdRole = role)
                .ReturnsAsync(roleId);

            // ACT
            var result = await _handler.Handle(command, CancellationToken.None);

            // ASSERT
            result.IsSuccess.Should().BeTrue();
            result.Value.Should().Be(customerId);

            createdRole.Should().NotBeNull();
            createdRole!.TenantId.Should().Be(tenantId);
            createdRole.Name.Should().Be(RoleNames.Owner);

            createdTenantUser.Should().NotBeNull();
            createdTenantUser!.TenantId.Should().Be(tenantId);
            createdTenantUser.UserId.Should().Be(userId);
            createdTenantUser.RoleId.Should().Be(roleId);

            _hasherMock.Verify(h => h.Hash(command.Password), Times.Once);
            _uowMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
            _uowMock.Verify(u => u.CommitAsync(), Times.Once);
            _uowMock.Verify(u => u.RollbackAsync(), Times.Never);

            _customerRepoMock.Verify(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction?>()), Times.Once);
            _tenantRepoMock.Verify(r => r.AddAsync(It.IsAny<Tenant>(), It.IsAny<IDbTransaction?>()), Times.Once);
            _userRepoMock.Verify(r => r.AddAsync(It.IsAny<User>(), It.IsAny<IDbTransaction?>()), Times.Once);
            _roleRepoMock.Verify(r => r.AddAsync(It.IsAny<Role>(), It.IsAny<IDbTransaction?>()), Times.Once);
            _tenantUserRepoMock.Verify(r => r.AddAsync(It.IsAny<TenantUser>(), It.IsAny<IDbTransaction?>()), Times.Once);
            _auditRepoMock.Verify(r => r.SaveAsync(It.IsAny<AuditLog>(), It.IsAny<IDbTransaction?>()), Times.Exactly(5));
        }

        [Fact]
        public async Task Handle_Should_ReturnConflict_When_ContactEmailAlreadyExists()
        {
            // ARRANGE
            var command = CreateCommand();
            _customerRepoMock
                .Setup(r => r.ExistsByContactEmailAsync(command.ContactEmail))
                .ReturnsAsync(true);

            // ACT
            var result = await _handler.Handle(command, CancellationToken.None);

            // ASSERT
            result.IsFailure.Should().BeTrue();
            result.Error.Code.Should().Be("Customer.ContactEmailAlreadyExists");

            _uowMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
            _customerRepoMock.Verify(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction?>()), Times.Never);
        }

        [Fact]
        public async Task Handle_Should_ReturnConflict_When_UserEmailAlreadyExists()
        {
            // ARRANGE
            var command = CreateCommand();
            _userRepoMock
                .Setup(r => r.ExistsByEmailAsync(command.UserEmail))
                .ReturnsAsync(true);

            // ACT
            var result = await _handler.Handle(command, CancellationToken.None);

            // ASSERT
            result.IsFailure.Should().BeTrue();
            result.Error.Code.Should().Be("User.EmailAlreadyExists");

            _uowMock.Verify(u => u.BeginTransactionAsync(), Times.Never);
            _customerRepoMock.Verify(r => r.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction?>()), Times.Never);
        }

        [Fact]
        public async Task Handle_Should_Rollback_When_RoleCreationFails()
        {
            // ARRANGE
            var command = CreateCommand();
            var customerId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();

            SetupHappyPath(_customerRepoMock, _tenantRepoMock, _userRepoMock, _roleRepoMock,
                _uowMock, customerId, tenantId, userId, Guid.NewGuid());

            _hasherMock.Setup(h => h.Hash(command.Password)).Returns("hashed_password");
            _roleRepoMock
                .Setup(r => r.AddAsync(It.IsAny<Role>(), It.IsAny<IDbTransaction?>()))
                .ThrowsAsync(new Exception("Role insert failed"));

            // ACT
            Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

            // ASSERT
            await act.Should().ThrowAsync<Exception>();

            _uowMock.Verify(u => u.RollbackAsync(), Times.Once);
            _uowMock.Verify(u => u.CommitAsync(), Times.Never);
            _auditRepoMock.Verify(r => r.SaveAsync(It.IsAny<AuditLog>(), It.IsAny<IDbTransaction?>()), Times.Never);
        }
    }
}
