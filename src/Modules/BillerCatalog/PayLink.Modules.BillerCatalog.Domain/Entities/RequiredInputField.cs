namespace PayLink.Modules.BillerCatalog.Domain.Entities;

public sealed class RequiredInputField
{
    private RequiredInputField() { }

    public int Id { get; private set; }
    public int BillerServiceId { get; private set; }
    public string FieldName { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string DataType { get; private set; } = string.Empty;
    public bool IsRequired { get; private set; }

    public static RequiredInputField Create(int billerServiceId, string fieldName, string displayName, string dataType, bool isRequired)
    {
        if (billerServiceId < 0) throw new ArgumentOutOfRangeException(nameof(billerServiceId));
        if (string.IsNullOrWhiteSpace(fieldName)) throw new ArgumentException("Field name is required.", nameof(fieldName));
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("Display name is required.", nameof(displayName));
        if (string.IsNullOrWhiteSpace(dataType)) throw new ArgumentException("Data type is required.", nameof(dataType));

        return new RequiredInputField
        {
            BillerServiceId = billerServiceId,
            FieldName = fieldName.Trim(),
            DisplayName = displayName.Trim(),
            DataType = dataType.Trim(),
            IsRequired = isRequired
        };
    }

    public void Update(string displayName, string dataType, bool isRequired)
    {
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("Display name is required.", nameof(displayName));
        if (string.IsNullOrWhiteSpace(dataType)) throw new ArgumentException("Data type is required.", nameof(dataType));
        DisplayName = displayName.Trim();
        DataType = dataType.Trim();
        IsRequired = isRequired;
    }
}
