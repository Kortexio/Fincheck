using Fincheck.Application.Abstractions;
using Fincheck.Application.Abstractions.Models;
using Fincheck.Application.Abstractions.Ports;
using Fincheck.Application.Abstractions.Repositories;
using Fincheck.Application.Authorization;
using Fincheck.Application.Common;
using Fincheck.Domain.Entities;
using Fincheck.Domain.Enums;
using Fincheck.Domain.ValueObjects;
using Fincheck.Shared;
using MediatR;
using System.Text.Json;

namespace Fincheck.Application.Features.Banking;

[RequirePermission(Permission.ManageBankAccounts)]
public sealed record ImportBankStatementPdfCommand(
    Guid? AccountId,
    string FileName,
    byte[] Content,
    bool CreateAccountIfMissing = true,
    bool UpdateCompanyFromStatement = true)
    : IRequest<Result<ImportBankStatementPdfResult>>;

public sealed record ImportBankStatementPdfResult(
    int ImportedCount,
    decimal Confidence,
    string? BankName,
    Guid DocumentId,
    Guid? AccountId = null,
    bool AccountCreated = false,
    bool CompanyUpdated = false,
    string? Iban = null,
    string? AccountHolderName = null,
    string? Swift = null);

public sealed class ImportBankStatementPdfCommandHandler
    : IRequestHandler<ImportBankStatementPdfCommand, Result<ImportBankStatementPdfResult>>
{
    private static readonly HashSet<string> PdfExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf"
    };

    private readonly IBankAccountRepository _accounts;
    private readonly IBankConnectionRepository _connections;
    private readonly IBankTransactionRepository _transactions;
    private readonly IDocumentRepository _documents;
    private readonly ICompanyRepository _companies;
    private readonly ITenantRepository _tenants;
    private readonly IPdfTextExtractor _pdfExtractor;
    private readonly IBankStatementParser _parser;
    private readonly ITenantContext _tenantContext;
    private readonly IUnitOfWork _uow;
    private readonly IClock _clock;

    public ImportBankStatementPdfCommandHandler(
        IBankAccountRepository accounts,
        IBankConnectionRepository connections,
        IBankTransactionRepository transactions,
        IDocumentRepository documents,
        ICompanyRepository companies,
        ITenantRepository tenants,
        IPdfTextExtractor pdfExtractor,
        IBankStatementParser parser,
        ITenantContext tenantContext,
        IUnitOfWork uow,
        IClock clock)
    {
        _accounts = accounts;
        _connections = connections;
        _transactions = transactions;
        _documents = documents;
        _companies = companies;
        _tenants = tenants;
        _pdfExtractor = pdfExtractor;
        _parser = parser;
        _tenantContext = tenantContext;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<ImportBankStatementPdfResult>> Handle(
        ImportBankStatementPdfCommand request,
        CancellationToken cancellationToken)
    {
        if (!_tenantContext.HasTenant)
            return Result.Failure<ImportBankStatementPdfResult>(ApplicationErrors.Common.TenantRequired);

        if (request.Content is null || request.Content.Length == 0)
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfEmpty", "O ficheiro PDF está vazio."));

        if (request.Content.Length > 15 * 1024 * 1024)
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfTooLarge", "O PDF não pode exceder 15 MB."));

        var fileName = string.IsNullOrWhiteSpace(request.FileName) ? "extrato.pdf" : request.FileName.Trim();
        var ext = Path.GetExtension(fileName);
        if (!string.IsNullOrEmpty(ext) && !PdfExtensions.Contains(ext))
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfInvalidType", "Apenas ficheiros PDF são suportados."));

        var document = Document.Create(
            _tenantContext.TenantId,
            fileName,
            DocumentType.BankStatement,
            ConfidenceScore.Create(0).Value);
        document.MarkProcessing();
        await _documents.AddAsync(document, cancellationToken);

        string text;
        try
        {
            text = await _pdfExtractor.ExtractTextAsync(request.Content, cancellationToken);
        }
        catch (Exception)
        {
            document.MarkFailed();
            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfExtractFailed", "Falha ao extrair texto do PDF."));
        }

        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length < 20)
        {
            document.MarkFailed();
            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation(
                    "Banking.PdfNoText",
                    "Não foi possível extrair texto do PDF. Se for um scan, configure OCR (Documents:TessDataPath)."));
        }

        ExtractedBankStatement extracted;
        try
        {
            extracted = await _parser.ParseAsync(text, cancellationToken);
        }
        catch (Exception)
        {
            document.MarkFailed();
            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfParseFailed", "O modelo não conseguiu interpretar o extrato."));
        }

        if (extracted.Lines.Count == 0)
        {
            document.MarkFailed();
            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfNoLines", "Nenhuma movimentação foi encontrada no extrato."));
        }

        var accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
        var accountCreated = false;
        BankAccount? account = null;

        if (request.AccountId is Guid selectedId)
            account = accounts.FirstOrDefault(a => a.Id.Value == selectedId);

        if (account is null)
            account = FindMatchingAccount(accounts, extracted);

        if (account is null && request.CreateAccountIfMissing)
        {
            var createdAccount = await TryCreateAccountAsync(extracted, cancellationToken);
            if (createdAccount.IsFailure)
            {
                document.MarkFailed();
                await _uow.SaveChangesAsync(cancellationToken);
                return Result.Failure<ImportBankStatementPdfResult>(createdAccount.Error);
            }

            if (createdAccount.Value is not null)
            {
                account = createdAccount.Value;
                accountCreated = !accounts.Any(a => a.Id == account.Id);
                accounts = await _accounts.ListByTenantAsync(_tenantContext.TenantId, cancellationToken);
            }
        }

        // Never dump into an unrelated account when auto-create was requested.
        if (account is null && !request.CreateAccountIfMissing && request.AccountId is null)
            account = accounts.FirstOrDefault();

        if (account is null)
        {
            document.MarkFailed();
            await _uow.SaveChangesAsync(cancellationToken);
            var detail = string.IsNullOrWhiteSpace(extracted.Iban) && string.IsNullOrWhiteSpace(extracted.AccountHint)
                ? "O extrato não tem IBAN/número de conta legível. Selecione uma conta destino ou use um PDF com IBAN."
                : "Não foi possível criar/associar a conta deste extrato. Selecione a conta destino manualmente.";
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.AccountRequired", detail));
        }

        if (account.Swift is null && !string.IsNullOrWhiteSpace(extracted.Swift))
        {
            var swiftFill = SwiftCode.CreateOptional(extracted.Swift);
            if (swiftFill.IsSuccess)
                account.SetSwift(swiftFill.Value);
        }

        var companyUpdated = false;
        if (request.UpdateCompanyFromStatement)
            companyUpdated = await TryUpdateCompanyAsync(extracted, cancellationToken);

        var currency = account.Currency;
        if (!string.IsNullOrWhiteSpace(extracted.CurrencyCode)
            && Enum.TryParse<Currency>(extracted.CurrencyCode, true, out var parsedCurrency))
        {
            currency = parsedCurrency;
        }

        // Flag only disputed lines (model vs heuristic disagreement), or whole set if confidence is very low.
        var lowConfidence = extracted.Confidence < 0.45m;
        var created = new List<BankTransaction>();
        foreach (var line in extracted.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.Description) && line.Amount == 0)
                continue;

            var money = Money.FromSigned(line.Amount, currency);
            var bookedAt = line.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var tx = BankTransaction.Create(
                _tenantContext.TenantId,
                account.Id,
                money,
                string.IsNullOrWhiteSpace(line.Description) ? "(extrato PDF)" : line.Description,
                new DateTimeOffset(bookedAt, TimeSpan.Zero));
            if (line.Suspect || lowConfidence)
                tx.MarkAnomaly();
            created.Add(tx);
        }

        if (created.Count == 0)
        {
            document.MarkFailed();
            await _uow.SaveChangesAsync(cancellationToken);
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Validation("Banking.PdfNoValidLines", "As linhas extraídas não são válidas."));
        }

        if (extracted.ClosingBalance is decimal closing)
            account.UpdateDetails(account.BankName, account.Iban, closing);

        var confidence = ConfidenceScore.Create(Math.Clamp(extracted.Confidence * 100m, 0, 100));
        var score = confidence.IsSuccess ? confidence.Value : ConfidenceScore.Create(50).Value;
        document.MarkExtracted(score);
        // Persist quality metrics (continuity / header / agreement / line source) for audit.
        document.SetExtractionJson(JsonSerializer.Serialize(extracted));

        await _transactions.AddRangeAsync(created, cancellationToken);
        try
        {
            await _uow.SaveChangesAsync(cancellationToken);
        }
        catch (Exception)
        {
            return Result.Failure<ImportBankStatementPdfResult>(
                Error.Conflict(
                    "Banking.PdfSaveFailed",
                    "Falha ao gravar as movimentações extraídas. Verifique os dados e tente novamente."));
        }

        return Result.Success(new ImportBankStatementPdfResult(
            created.Count,
            extracted.Confidence,
            extracted.BankName,
            document.Id.Value,
            account.Id.Value,
            accountCreated,
            companyUpdated,
            extracted.Iban,
            extracted.AccountHolderName,
            account.Swift?.Value ?? extracted.Swift));
    }

    private static BankAccount? FindMatchingAccount(
        IReadOnlyList<BankAccount> accounts,
        ExtractedBankStatement extracted)
    {
        if (!string.IsNullOrWhiteSpace(extracted.Iban))
        {
            var byIban = accounts.FirstOrDefault(a =>
                a.Iban.Value.Equals(extracted.Iban, StringComparison.OrdinalIgnoreCase));
            if (byIban is not null)
                return byIban;
        }

        var hintDigits = DigitsOnly(extracted.AccountHint);
        if (hintDigits.Length >= 6)
        {
            var byHint = accounts.FirstOrDefault(a =>
                DigitsOnly(a.Iban.Value).Contains(hintDigits, StringComparison.Ordinal));
            if (byHint is not null)
                return byHint;
        }

        return null;
    }

    private static string DigitsOnly(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : new string(value.Where(char.IsDigit).ToArray());

    private async Task<Result<BankAccount?>> TryCreateAccountAsync(
        ExtractedBankStatement extracted,
        CancellationToken ct)
    {
        var ibanRaw = ResolveIbanForAccount(extracted);
        if (string.IsNullOrWhiteSpace(ibanRaw))
        {
            return Result.Failure<BankAccount?>(
                Error.Validation(
                    "Banking.IbanRequired",
                    "Não foi possível ler o IBAN do extrato. Selecione a conta destino ou use um PDF com IBAN visível."));
        }

        var ibanResult = Iban.Create(ibanRaw);
        if (ibanResult.IsFailure)
            return Result.Failure<BankAccount?>(ibanResult.Error);

        var existing = await _accounts.ListByTenantAsync(_tenantContext.TenantId, ct);
        var match = existing.FirstOrDefault(a =>
            a.Iban.Value.Equals(ibanResult.Value.Value, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
            return Result.Success<BankAccount?>(match);

        var currency = Currency.EUR;
        if (!string.IsNullOrWhiteSpace(extracted.CurrencyCode)
            && Enum.TryParse<Currency>(extracted.CurrencyCode, true, out var parsed))
            currency = parsed;

        var bankName = string.IsNullOrWhiteSpace(extracted.BankName) ? "Conta (extrato)" : extracted.BankName.Trim();
        var balanceAmount = extracted.ClosingBalance
                            ?? extracted.Lines.LastOrDefault(l => l.Balance is not null)?.Balance
                            ?? 0m;

        var connection = BankConnection.CreatePending(_tenantContext.TenantId, "Manual");
        connection.MarkConnected($"manual-{Guid.NewGuid():N}");
        connection.MarkSynced(_clock.UtcNow);
        await _connections.AddAsync(connection, ct);

        var balance = Money.FromSigned(balanceAmount, currency);
        var swift = SwiftCode.CreateOptional(extracted.Swift);
        if (swift.IsFailure)
            return Result.Failure<BankAccount?>(swift.Error);

        var account = BankAccount.Create(
            _tenantContext.TenantId,
            connection.Id,
            ibanResult.Value,
            bankName,
            currency,
            balance,
            swift.Value);
        account.UpdateBalance(balance, _clock.UtcNow);
        await _accounts.AddAsync(account, ct);
        return Result.Success<BankAccount?>(account);
    }

    /// <summary>
    /// Prefer real IBAN from the PDF; otherwise build a stable synthetic IBAN from bank + account number
    /// so each distinct statement account gets its own BankAccount (instead of dumping into the first one).
    /// </summary>
    private static string? ResolveIbanForAccount(ExtractedBankStatement extracted)
    {
        if (!string.IsNullOrWhiteSpace(extracted.Iban))
            return extracted.Iban.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

        var hint = extracted.AccountHint?.Trim();
        if (string.IsNullOrWhiteSpace(hint))
            return null;

        var compact = hint.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        if (compact.StartsWith("PT", StringComparison.Ordinal) && compact.Length is >= 15 and <= 34)
            return compact;

        var digits = DigitsOnly(hint);
        if (digits.Length < 6)
            return null;

        var bankKey = string.IsNullOrWhiteSpace(extracted.BankName) ? "MANUAL" : extracted.BankName.Trim().ToUpperInvariant();
        var payload = System.Text.Encoding.UTF8.GetBytes($"{bankKey}|{digits}");
        var hash = System.Security.Cryptography.SHA256.HashData(payload);
        var hex = Convert.ToHexString(hash); // 0-9A-F
        return "PT00" + hex[..21];
    }

    private async Task<bool> TryUpdateCompanyAsync(ExtractedBankStatement extracted, CancellationToken ct)
    {
        var hasAny = !string.IsNullOrWhiteSpace(extracted.AccountHolderName)
                     || !string.IsNullOrWhiteSpace(extracted.HolderNif)
                     || !string.IsNullOrWhiteSpace(extracted.AddressLine)
                     || !string.IsNullOrWhiteSpace(extracted.City);
        if (!hasAny)
            return false;

        var company = await _companies.GetByTenantAsync(_tenantContext.TenantId, ct);
        var tenant = await _tenants.GetByIdAsync(_tenantContext.TenantId, ct);
        if (tenant is null)
            return false;

        if (company is null)
        {
            var name = extracted.AccountHolderName ?? tenant.Name;
            var created = Company.Create(
                _tenantContext.TenantId,
                name,
                extracted.AccountHolderName,
                extracted.HolderNif,
                extracted.AddressLine,
                extracted.City,
                extracted.PostalCode,
                extracted.Country ?? "PT");
            if (created.IsFailure)
                return false;
            await _companies.AddAsync(created.Value, ct);
            tenant.Rename(name);
            return true;
        }

        if (company.IsComplete
            && string.IsNullOrWhiteSpace(extracted.HolderNif)
            && string.IsNullOrWhiteSpace(extracted.AddressLine))
            return false;

        var newName = !string.IsNullOrWhiteSpace(extracted.AccountHolderName)
                      && (company.Name.StartsWith("Demo", StringComparison.OrdinalIgnoreCase)
                          || !company.IsComplete)
            ? extracted.AccountHolderName!
            : company.Name;

        var update = company.UpdateProfile(
            newName,
            extracted.AccountHolderName ?? company.LegalName,
            extracted.HolderNif ?? company.Nif?.Value,
            extracted.AddressLine ?? company.AddressLine,
            extracted.City ?? company.City,
            extracted.PostalCode ?? company.PostalCode,
            extracted.Country ?? company.Country ?? "PT",
            company.Phone,
            company.ContactEmail);

        if (update.IsFailure)
            return false;

        tenant.Rename(company.Name);
        return true;
    }
}
