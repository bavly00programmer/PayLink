using PayLink.Modules.Notifications.Application.Notifications;

namespace PayLink.Modules.Notifications.Infrastructure.Contacts;

/// <summary>
/// Simulated default contact provider until Accounts exposes real customer
/// contact targets. Registered with TryAdd so a real adapter replaces it.
/// </summary>
public sealed class SimulatedCustomerContactProvider : ICustomerContactProvider
{
    public Task<CustomerContact?> GetContactAsync(string customerId, CancellationToken cancellationToken = default)
        => Task.FromResult<CustomerContact?>(new CustomerContact(
            PhoneNumber: "+201000000000",
            Email: "customer@paylink.local",
            PushDeviceToken: "simulated-device-token"));
}
