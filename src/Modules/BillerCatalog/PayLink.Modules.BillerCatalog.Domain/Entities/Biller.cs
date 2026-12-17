namespace PayLink.Modules.BillerCatalog.Domain.Entities;

public sealed class Biller
{
    private readonly List<BillerService> _services = new();
    private Biller() { }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public IReadOnlyCollection<BillerService> Services => _services.AsReadOnly();

    public static Biller Create(string name, string code)
    {
        ValidateText(name, nameof(name));
        ValidateCode(code);
        return new Biller { Name = name.Trim(), Code = code.Trim().ToUpperInvariant(), IsActive = true };
    }

    public void Update(string name, string code)
    {
        ValidateText(name, nameof(name));
        ValidateCode(code);
        Name = name.Trim();
        Code = code.Trim().ToUpperInvariant();
    }

    public void Enable() => IsActive = true;
    public void Disable() => IsActive = false;

    public BillerService AddService(string name, string code, decimal minAmount, decimal maxAmount)
    {
        if (_services.Any(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Service code '{code}' already exists for this biller.");

        var service = BillerService.Create(Id, name, code, minAmount, maxAmount);
        _services.Add(service);
        return service;
    }

    private static void ValidateText(string value, string parameter)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Value is required.", parameter);
    }

    private static void ValidateCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", nameof(code));
        if (code.Length > 64)
            throw new ArgumentException("Code cannot exceed 64 characters.", nameof(code));
    }
}
