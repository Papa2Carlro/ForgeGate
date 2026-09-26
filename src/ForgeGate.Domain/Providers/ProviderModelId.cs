namespace ForgeGate.Domain.Providers;

public readonly record struct ProviderModelId
{
    public string Value { get; }

    private ProviderModelId(string value)
    {
        Value = value ?? throw new ArgumentNullException(nameof(value));
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("ProviderModelId cannot be empty", nameof(value));
    }

    public static ProviderModelId From(string value) => new(value);
}
