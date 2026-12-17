namespace PayLink.Modules.BillerCatalog.Domain.Billers;

public sealed class BillerService
{
    private readonly List<RequiredInputField> _requiredInputFields = [];

    public int Id { get; private set; }
    public int BillerId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public ServiceFeeCategory FeeCategory { get; private set; }
    public BillerIntegrationMode IntegrationMode { get; private set; }
    public decimal MinAmount { get; private set; }
    public decimal MaxAmount { get; private set; }
    public bool IsActive { get; private set; }
    public IReadOnlyList<RequiredInputField> RequiredInputFields => _requiredInputFields;

    private BillerService() { }

    internal static BillerService Create(
        int billerId,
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
        var normalizedName = BillerValidation.NormalizeName(name, nameof(name));
        BillerValidation.ValidateAmountBounds(minAmount, maxAmount);

        var service = new BillerService
        {
            BillerId = billerId,
            Code = normalizedCode,
            Name = normalizedName,
            FeeCategory = feeCategory,
            IntegrationMode = integrationMode,
            MinAmount = minAmount,
            MaxAmount = maxAmount,
            IsActive = isActive
        };

        service.ReplaceRequiredInputFields(requiredInputFields);
        return service;
    }

    public void Update(
        string name,
        ServiceFeeCategory feeCategory,
        BillerIntegrationMode integrationMode,
        decimal minAmount,
        decimal maxAmount,
        IEnumerable<RequiredInputField> requiredInputFields)
    {
        Name = BillerValidation.NormalizeName(name, nameof(name));
        BillerValidation.ValidateAmountBounds(minAmount, maxAmount);
        FeeCategory = feeCategory;
        IntegrationMode = integrationMode;
        MinAmount = minAmount;
        MaxAmount = maxAmount;
        ReplaceRequiredInputFields(requiredInputFields);
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    private void ReplaceRequiredInputFields(IEnumerable<RequiredInputField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var list = fields.ToList();
        var duplicate = list
            .GroupBy(f => f.FieldName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
            throw new ArgumentException($"Duplicate required input field '{duplicate.Key}'.", nameof(fields));

        _requiredInputFields.Clear();
        _requiredInputFields.AddRange(list);
    }
}
