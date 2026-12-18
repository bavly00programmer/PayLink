namespace PayLink.Modules.FeesAndCommissions.Domain.Promotions;

public sealed class Promotion
{
    private Promotion() { }

    public Guid Id { get; private set; }
    public int BillerServiceId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public bool IsEnabled { get; private set; }

    public static Promotion Create(int billerServiceId, string name, DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        if (billerServiceId <= 0) throw new ArgumentOutOfRangeException(nameof(billerServiceId));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Promotion name is required.", nameof(name));
        if (endsAt <= startsAt) throw new ArgumentException("Promotion end must be after its start.", nameof(endsAt));

        return new Promotion
        {
            Id = Guid.NewGuid(),
            BillerServiceId = billerServiceId,
            Name = name.Trim(),
            StartsAt = startsAt.ToUniversalTime(),
            EndsAt = endsAt.ToUniversalTime(),
            IsEnabled = true
        };
    }

    public bool IsActiveAt(DateTimeOffset instant)
        => IsEnabled && StartsAt <= instant.ToUniversalTime() && instant.ToUniversalTime() < EndsAt;

    public void Disable() => IsEnabled = false;
}
