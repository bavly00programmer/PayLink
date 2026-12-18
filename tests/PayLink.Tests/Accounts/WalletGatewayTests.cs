using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Application.Wallet;
using PayLink.Modules.Accounts.Domain.Entities;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Accounts.Infrastructure.Services;

namespace PayLink.Tests.Accounts;

public sealed class WalletGatewayTests : IAsyncLifetime
{
    private SqliteConnection _connection = null!;
    private AccountsDbContext _db = null!;
    private Wallet _wallet = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AccountsDbContext>()
            .UseSqlite(_connection)
            .Options;

        _db = new AccountsDbContext(options);
        await _db.Database.EnsureCreatedAsync();

        var user = new ApplicationUser
        {
            Id = "customer-1",
            UserName = "customer-1",
            NormalizedUserName = "CUSTOMER-1",
            Email = "customer@example.test",
            NormalizedEmail = "CUSTOMER@EXAMPLE.TEST",
            FullName = "Test Customer"
        };

        _db.Users.Add(user);
        _wallet = Wallet.Create(user.Id);
        _db.Wallets.Add(_wallet);
        await _db.SaveChangesAsync();

        var walletService = new WalletService(_db, TimeProvider.System);
        await walletService.TopUpAsync(user.Id, 100m, TopUpMethod.SimulatedCard);
    }

    [Fact]
    public async Task Hold_Uses_Total_Amount_And_Is_Idempotent()
    {
        var gateway = new WalletGateway(_db, TimeProvider.System);

        var first = await gateway.TryHoldAsync("customer-1", "PAY-1", 80m);
        var retry = await gateway.TryHoldAsync("customer-1", "PAY-1", 80m);

        Assert.True(first);
        Assert.True(retry);

        var wallet = new WalletService(_db, TimeProvider.System);
        var balance = await wallet.GetBalanceAsync("customer-1");

        Assert.NotNull(balance);
        Assert.Equal(20m, balance.AvailableBalance);
        Assert.Equal(80m, balance.HeldBalance);
    }

    [Fact]
    public async Task Insufficient_Funds_Does_Not_Create_A_Hold()
    {
        var gateway = new WalletGateway(_db, TimeProvider.System);

        var result = await gateway.TryHoldAsync("customer-1", "PAY-2", 120m);

        Assert.False(result);
        Assert.Empty(await _db.WalletHolds.ToListAsync());
    }

    [Fact]
    public async Task Release_Is_Idempotent_And_Restores_Available_Funds()
    {
        var gateway = new WalletGateway(_db, TimeProvider.System);

        Assert.True(await gateway.TryHoldAsync("customer-1", "PAY-3", 80m));

        await gateway.ReleaseAsync("PAY-3");
        await gateway.ReleaseAsync("PAY-3");

        var balance = await new WalletService(_db, TimeProvider.System)
            .GetBalanceAsync("customer-1");

        Assert.NotNull(balance);
        Assert.Equal(100m, balance.AvailableBalance);
        Assert.Equal(0m, balance.HeldBalance);

        var releaseEntries = await _db.LedgerEntries
            .Where(x => x.ReferenceId == "PAY-3"
                && x.EntryType == LedgerEntryType.Release)
            .ToListAsync();

        Assert.Equal(2, releaseEntries.Count);

        Assert.Single(releaseEntries, x =>
            x.BalanceBucket == BalanceBucket.Held &&
            x.Amount == -80m);

        Assert.Single(releaseEntries, x =>
            x.BalanceBucket == BalanceBucket.Available &&
            x.Amount == 80m);
    }

    [Fact]
    public async Task Capture_Is_Idempotent_And_Does_Not_Release_Funds()
    {
        var gateway = new WalletGateway(_db, TimeProvider.System);
        Assert.True(await gateway.TryHoldAsync("customer-1", "PAY-4", 80m));

        await gateway.CaptureAsync("PAY-4");
        await gateway.CaptureAsync("PAY-4");

        var balance = await new WalletService(_db, TimeProvider.System).GetBalanceAsync("customer-1");

        Assert.NotNull(balance);
        Assert.Equal(20m, balance.AvailableBalance);
        Assert.Equal(0m, balance.HeldBalance);
        Assert.Equal(1, await _db.LedgerEntries.CountAsync(x =>
            x.ReferenceId == "PAY-4" && x.EntryType == LedgerEntryType.Capture));
    }

    [Fact]
    public async Task Same_Payment_Reference_Cannot_Be_Held_Again_After_Release()
    {
        var gateway = new WalletGateway(_db, TimeProvider.System);
        Assert.True(await gateway.TryHoldAsync("customer-1", "PAY-5", 50m));
        await gateway.ReleaseAsync("PAY-5");

        Assert.False(await gateway.TryHoldAsync("customer-1", "PAY-5", 50m));
    }

    [Fact]
    public async Task Agent_commission_credits_the_wallet_once_and_rejects_conflicting_retries()
    {
        var agent = new ApplicationUser
        {
            Id = "agent-1",
            UserName = "agent-1",
            NormalizedUserName = "AGENT-1",
            Email = "agent@example.test",
            NormalizedEmail = "AGENT@EXAMPLE.TEST",
            FullName = "Test Agent"
        };
        _db.Users.Add(agent);
        _db.AgentProfiles.Add(AgentProfile.Create(agent.Id, "TERM-COMM"));
        _db.Wallets.Add(Wallet.Create(agent.Id));
        await _db.SaveChangesAsync();

        var gateway = new WalletGateway(_db, TimeProvider.System);
        await gateway.CreditAgentCommissionAsync(agent.Id, "PAY-COMM-1", 1.00m);
        await gateway.CreditAgentCommissionAsync(agent.Id, "PAY-COMM-1", 1.00m);

        var balance = await new WalletService(_db, TimeProvider.System).GetBalanceAsync(agent.Id);
        Assert.NotNull(balance);
        Assert.Equal(1.00m, balance.AvailableBalance);
        Assert.Equal(1, await _db.LedgerEntries.CountAsync(x =>
            x.ReferenceType == "AgentCommission" && x.ReferenceId == "PAY-COMM-1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gateway.CreditAgentCommissionAsync(agent.Id, "PAY-COMM-1", 2.00m));
    }
    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
