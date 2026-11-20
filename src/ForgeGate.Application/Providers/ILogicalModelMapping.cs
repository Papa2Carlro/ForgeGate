using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

/// <summary>
/// Explicit owner-defined mapping from a provider-native model id to a logical model id.
/// No heuristics: unmapped models return null and are not routable.
/// </summary>
public interface ILogicalModelMapping
{
    LogicalModelId? Resolve(ProviderId providerId, string providerNativeModelId);
}

public sealed class StaticLogicalModelMapping : ILogicalModelMapping
{
    public static readonly StaticLogicalModelMapping Empty = new(new Dictionary<string, IReadOnlyDictionary<string, string>>());

    private readonly Dictionary<string, Dictionary<string, string>> _map;

    /// <param name="map">provider id -> (native model id -> logical model id)</param>
    public StaticLogicalModelMapping(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (provider, models) in map)
        {
            var inner = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (native, logical) in models)
            {
                if (string.IsNullOrWhiteSpace(native) || string.IsNullOrWhiteSpace(logical))
                    continue;
                inner[native] = logical;
            }
            _map[provider] = inner;
        }
    }

    public LogicalModelId? Resolve(ProviderId providerId, string providerNativeModelId)
    {
        if (_map.TryGetValue(providerId.Value, out var models)
            && models.TryGetValue(providerNativeModelId, out var logical))
        {
            return LogicalModelId.From(logical);
        }
        return null;
    }
}
