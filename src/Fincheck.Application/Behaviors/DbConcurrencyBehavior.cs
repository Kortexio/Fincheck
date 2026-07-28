using Fincheck.Application.Abstractions;
using MediatR;

namespace Fincheck.Application.Behaviors;

public sealed class DbConcurrencyBehavior<TRequest, TResponse>(IDbWorkSerializer serializer)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
        => serializer.SerializeAsync(_ => next(), cancellationToken);
}
