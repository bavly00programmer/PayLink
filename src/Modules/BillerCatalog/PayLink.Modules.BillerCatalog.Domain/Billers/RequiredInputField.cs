namespace PayLink.Modules.BillerCatalog.Domain.Billers;

public sealed class RequiredInputField
{
    public int Id { get; private set; }
    public int BillerServiceId { get; private set; }
    public string FieldName { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string DataType { get; private set; } = "string";
    public bool IsRequired { get; private set; } = true;

    private RequiredInputField() { }

    public static RequiredInputField Create(string fieldName, string displayName, string dataType = "string", bool isRequired = true)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
            throw new ArgumentException("Field name is required.", nameof(fieldName));
        if (string.IsNullOrWhiteSpace(displayName))
            throw new ArgumentException("Display name is required.", nameof(displayName));
        if (string.IsNullOrWhiteSpace(dataType))
            throw new ArgumentException("Data type is required.", nameof(dataType));

        return new RequiredInputField
        {
            FieldName = fieldName.Trim(),
            DisplayName = displayName.Trim(),
            DataType = dataType.Trim(),
            IsRequired = isRequired
        };
    }
}
