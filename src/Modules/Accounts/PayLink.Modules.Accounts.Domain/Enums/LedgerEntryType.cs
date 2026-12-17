namespace PayLink.Modules.Accounts.Domain.Enums;

public enum LedgerEntryType
{
    TopUp = 0,
    Hold = 1,
    Capture = 2,
    Release = 3,
    Refund = 4,
    Commission = 5
}
