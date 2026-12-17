namespace PayLink.Modules.BillerCatalog.Domain.Entities;

public sealed class BillerService
{
    private readonly List<RequiredInputField> _requiredInputFields = new();
    private BillerService() { }

    public int Id { get; private set; }
    public int BillerId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public decimal MinAmount { get; private set; }
    public decimal MaxAmount { get; private set; }
    public bool IsActive { get; private set; }
    public IReadOnlyCollection<RequiredInputField> RequiredInputFields => _requiredInputFields.AsReadOnly();

    public static BillerService Create(int billerId, string name, string code, decimal minAmount, decimal maxAmount)
    {
        if (billerId < 0) throw new ArgumentOutOfRangeException(nameof(billerId));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Service name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(code) || code.Length > 64) throw new ArgumentException("A valid service code is required.", nameof(code));
        if (minAmount < 5m) throw new ArgumentOutOfRangeException(nameof(minAmount), "Minimum single-payment amount is 5 EGP.");
        if (maxAmount > 10_000m || maxAmount < minAmount) throw new ArgumentOutOfRangeException(nameof(maxAmount), "Maximum single-payment amount cannot exceed 10,000 EGP and cannot be below the minimum.");

        return new BillerService
        {
            BillerId = billerId,
            Name = name.Trim(),
            Code = code.Trim().ToUpperInvariant(),
            MinAmount = decimal.Round(minAmount, 2, MidpointRounding.ToEven),
            MaxAmount = decimal.Round(maxAmount, 2, MidpointRounding.ToEven),
            IsActive = true
        };
    }

    public void Update(string name, string code, decimal minAmount, decimal maxAmount)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Service name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(code) || code.Length > 64) throw new ArgumentException("A valid service code is required.", nameof(code));
        if (minAmount < 5m) throw new ArgumentOutOfRangeException(nameof(minAmount), "Minimum single-payment amount is 5 EGP.");
        if (maxAmount > 10_000m || maxAmount < minAmount) throw new ArgumentOutOfRangeException(nameof(maxAmount), "Maximum single-payment amount cannot exceed 10,000 EGP and cannot be below the minimum.");

        Name = name.Trim();
        Code = code.Trim().ToUpperInvariant();
        MinAmount = decimal.Round(minAmount, 2, MidpointRounding.ToEven);
        MaxAmount = decimal.Round(maxAmount, 2, MidpointRounding.ToEven);
    }

    public void Enable() => IsActive = true;
    public void Disable() => IsActive = false;

    public RequiredInputField AddRequiredInputField(string fieldName, string displayName, string dataType, bool isRequired)
    {
        if (_requiredInputFields.Any(x => string.Equals(x.FieldName, fieldName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Input field '{fieldName}' already exists.");

        var field = RequiredInputField.Create(Id, fieldName, displayName, dataType, isRequired);
        _requiredInputFields.Add(field);
        return field;
    }
}
