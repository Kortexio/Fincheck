namespace Fincheck.Domain.Enums;

public enum AlertRuleType
{
    BalanceBelow = 1,
    Anomaly = 2,
    NegativeForecast = 3,
    InvoiceDueSoon = 4,
    InvoiceOverdue = 5,
    ExpenseAboveThreshold = 6,
    CustomerPaymentOverdue = 7
}
