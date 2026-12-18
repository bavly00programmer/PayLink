namespace PayLink.Modules.BillerCatalog.Domain.Billers;

public sealed class Biller
{
    private readonly List<BillerService> _services = [];

    public int Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public IReadOnlyList<BillerService> Services => _services;

    private Biller() { }

    public static Biller Create(string code, string name, bool isActive = true)
    {
        return new Biller
        {
            Code = BillerValidation.NormalizeCode(code, nameof(code)),
            Name = BillerValidation.NormalizeName(name, nameof(name)),
            IsActive = isActive
        };
    }

    public void Update(string name)
    {
        Name = BillerValidation.NormalizeName(name, nameof(name));
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    public BillerService AddService(
        string code,
        string name,
        ServiceFeeCategory feeCategory,
        BillerIntegrationMode integrationMode,
        decimal minAmount,
        decimal maxAmount,
        IEnumerable<RequiredInputField> requiredInputFields,
        bool isActive = true)
    {
        var normalizedCode = BillerValidation.NormalizeCode(code, nameof(code));
        if (_services.Any(s => string.Equals(s.Code, normalizedCode, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"Service code '{normalizedCode}' already exists on biller '{Code}'.", nameof(code));

        var service = BillerService.Create(
            Id,
            normalizedCode,
            name,
            feeCategory,
            integrationMode,
            minAmount,
            maxAmount,
            requiredInputFields,
            isActive);

        _services.Add(service);
        return service;
    }
}

internal static class BillerValidation
{
    public static string NormalizeCode(string code, string paramName)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", paramName);
        return code.Trim().ToUpperInvariant();
    }

    public static string NormalizeName(string name, string paramName)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Name is required.", paramName);
        return name.Trim();
    }

    public static void ValidateAmountBounds(decimal minAmount, decimal maxAmount)
    {
        if (minAmount < 0)
            throw new ArgumentException("Minimum amount cannot be negative.", nameof(minAmount));
        if (maxAmount <= 0)
            throw new ArgumentException("Maximum amount must be positive.", nameof(maxAmount));
        if (minAmount > maxAmount)
            throw new ArgumentException("Minimum amount cannot exceed maximum amount.", nameof(minAmount));
    }
}
