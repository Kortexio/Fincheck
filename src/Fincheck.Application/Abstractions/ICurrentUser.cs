using Fincheck.Domain.ValueObjects;

namespace Fincheck.Application.Abstractions;

public interface ICurrentUser
{
    ExternalUserId ExternalId { get; }
    string Email { get; }
    bool IsAuthenticated { get; }
}
