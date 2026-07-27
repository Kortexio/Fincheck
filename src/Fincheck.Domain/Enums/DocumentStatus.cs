namespace Fincheck.Domain.Enums;

public enum DocumentStatus
{
    Received = 1,
    Processing = 2,
    Extracted = 3,
    NeedsReview = 4,
    Linked = 5,
    Failed = 6,
    Archived = 7
}
