namespace Fincheck.Application.Abstractions.Ports;

public interface IIngestionMailbox
{
    /// <summary>Builds invoices+{schema}@domain, or null when domain is not configured.</summary>
    string? FormatAddress(string schemaName);
}
