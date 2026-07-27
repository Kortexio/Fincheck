namespace Fincheck.Domain.Events;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
