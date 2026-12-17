using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters;

public sealed class BillerAdapterFactory : IBillerAdapterFactory
{
    private readonly Dictionary<string, IBillerAdapter> _adapters;

    public BillerAdapterFactory(IEnumerable<IBillerAdapter> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);

        _adapters = new Dictionary<string, IBillerAdapter>(StringComparer.OrdinalIgnoreCase);
        foreach (var adapter in adapters)
        {
            if (string.IsNullOrWhiteSpace(adapter.BillerCode))
            {
                throw new ArgumentException("Biller adapter must declare a non-empty BillerCode.", nameof(adapters));
            }

            _adapters[adapter.BillerCode] = adapter;
        }
    }

    public IBillerAdapter Resolve(string billerCode)
    {
        if (string.IsNullOrWhiteSpace(billerCode) || !_adapters.TryGetValue(billerCode, out var adapter))
        {
            throw new BillerAdapterNotFoundException(billerCode);
        }

        return adapter;
    }
}
