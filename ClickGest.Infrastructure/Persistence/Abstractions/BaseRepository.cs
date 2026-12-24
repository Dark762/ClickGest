using ClickGest.Shared.Abstractions;

namespace ClickGest.Infrastructure.Persistence.Abstractions
{
    // Persistence must not publish audit events or serialize domain entities.
    // The application use case owns explicit audit writes and the transaction.
    public abstract class BaseRepository<T> where T : Entity
    {
        protected readonly IDbConnectionFactory _connectionFactory;

        protected BaseRepository(IDbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }
    }
}
