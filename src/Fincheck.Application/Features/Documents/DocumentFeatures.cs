using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Application.DTOs;
using Fincheck.Domain.Enums;
using Fincheck.Shared;
using MediatR;

namespace Fincheck.Application.Features.Documents;

[RequirePermission(Permission.ReviewDocuments)]
public sealed record ListPendingDocumentsQuery : IRequest<Result<IReadOnlyList<DocumentReviewDto>>>;

public sealed class ListPendingDocumentsQueryHandler
    : IRequestHandler<ListPendingDocumentsQuery, Result<IReadOnlyList<DocumentReviewDto>>>
{
    private readonly IDocumentRepository _documents;
    private readonly ITenantContext _tenantContext;

    public ListPendingDocumentsQueryHandler(IDocumentRepository documents, ITenantContext tenantContext)
    {
        _documents = documents;
        _tenantContext = tenantContext;
    }

    public async Task<Result<IReadOnlyList<DocumentReviewDto>>> Handle(
        ListPendingDocumentsQuery request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<IReadOnlyList<DocumentReviewDto>>(ApplicationErrors.Common.TenantRequired);

        var docs = await _documents.ListPendingReviewAsync(_tenantContext.TenantId, cancellationToken);
        var dtos = docs.Select(d => new DocumentReviewDto(
            d.Id.Value,
            d.InvoiceId?.Value,
            d.FileName,
            d.Status.ToString(),
            d.Confidence.Value,
            d.ReceivedAt)).ToList();

        return Result.Success<IReadOnlyList<DocumentReviewDto>>(dtos);
    }
}
