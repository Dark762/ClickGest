using ClickGest.Application.Common;
using ClickGest.Application.Features.Customers.Commands;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using FluentAssertions;
using Moq;
using System.Data;
using Xunit;

namespace ClickGest.Application.UnitTests
{
    public class CreateCustomerHandlerTests
    {
        private readonly Mock<IUnitOfWork> _uowMock;
        private readonly Mock<IPasswordHasher> _hasherMock;
        private readonly CreateCustomerCommandHandler _handler;

        public CreateCustomerHandlerTests()
        {
            _uowMock = new Mock<IUnitOfWork>();
            _hasherMock = new Mock<IPasswordHasher>();

            _handler = new CreateCustomerCommandHandler(_uowMock.Object, _hasherMock.Object);
        }

        [Fact]
        public async Task Handle_Should_CompleteTransaction_When_DataIsValid()
        {
            // ARRANGE (Preparar datos)
            var command = new CreateCustomerCommand(
                FullName: "Test User",
                TaxId: "12345678Z",
                DocumentTypeId: "NIF",
                ContactEmail: "test@clickgest.com",
                CommercialName: "Test Company",
                UserEmail: "admin@test.com",
                Password: "Password123!",
                UserFullName: "Admin User",
                TaxIdTenant: "12345678Z"
            );

            var mockTransaction = new Mock<IDbTransaction>();
            _uowMock.Setup(u => u.Transaction).Returns(mockTransaction.Object);

            _uowMock.Setup(u => u.Customers.ExistsByTaxIdAsync(command.TaxId))
                    .ReturnsAsync(false);

            _uowMock.Setup(u => u.Customers.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction>())).ReturnsAsync(new Guid());
            _uowMock.Setup(u => u.Tenants.AddAsync(It.IsAny<Tenant>(), It.IsAny<IDbTransaction>())).ReturnsAsync(new Guid());

            _hasherMock.Setup(h => h.Hash(It.IsAny<string>()))
                .Returns("hashed_password");

            _uowMock.Setup(u => u.Users.AddAsync(It.IsAny<User>(), It.IsAny<IDbTransaction>())).ReturnsAsync(new Guid());

            var mockTenantUserRepo = new Mock<ITenantUserRepository>();
            mockTenantUserRepo.Setup(r => r.AddAsync(It.IsAny<TenantUser>(), It.IsAny<IDbTransaction>())).Returns(Task.CompletedTask);
            _uowMock.Setup(u => u.TenantUsers).Returns(mockTenantUserRepo.Object);

            var result = await _handler.Handle(command, CancellationToken.None);

            // ASSERT (Verificar resultados)
            result.IsSuccess.Should().BeTrue();
            result.Value.Should().NotBeEmpty();

            _hasherMock.Verify(h => h.Hash(command.Password), Times.Once);

            _uowMock.Verify(u => u.BeginTransactionAsync(), Times.Once);
            _uowMock.Verify(u => u.CommitAsync(), Times.Once);
            _uowMock.Verify(u => u.RollbackAsync(), Times.Never);

            _uowMock.Verify(u => u.Customers.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction>()), Times.Once);
            _uowMock.Verify(u => u.Tenants.AddAsync(It.IsAny<Tenant>(), It.IsAny<IDbTransaction>()), Times.Once);
            _uowMock.Verify(u => u.Users.AddAsync(It.IsAny<User>(), It.IsAny<IDbTransaction>()), Times.Once);
            mockTenantUserRepo.Verify(r => r.AddAsync(It.IsAny<TenantUser>(), It.IsAny<IDbTransaction>()), Times.Once);
        }

        [Fact]
        public async Task Handle_Should_Rollback_When_RepositoryFails()
        {
            // ARRANGE
            var command = new CreateCustomerCommand("Error", "123", "NIF", "e@e.com", "Err", "u@u.com", "p", "u","123");

           
            _uowMock.Setup(u => u.Customers.AddAsync(It.IsAny<Customer>(), It.IsAny<IDbTransaction>()))
                    .ThrowsAsync(new Exception("Database connection failed"));

            // ACT
            Func<Task> act = async () => await _handler.Handle(command, CancellationToken.None);

            // ASSERT
            await act.Should().ThrowAsync<Exception>();

            _uowMock.Verify(u => u.RollbackAsync(), Times.Once);
            _uowMock.Verify(u => u.CommitAsync(), Times.Never);
        }
    }
}
