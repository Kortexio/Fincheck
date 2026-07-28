namespace Fincheck.Domain.Enums;

public enum BankConnectionStatus
{
    Pending = 1,
    Connected = 2,
    Expired = 3,
    Revoked = 4,
    Error = 5,
    RequiresReauth = 6
}
