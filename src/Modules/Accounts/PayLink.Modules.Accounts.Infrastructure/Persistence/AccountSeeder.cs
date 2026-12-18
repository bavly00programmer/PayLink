using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Accounts.Domain.Entities;

namespace PayLink.Modules.Accounts.Infrastructure.Persistence;

public static class AccountSeeder
{
    private const string AdminRole = "Admin";

    public static async Task SeedAdminAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var configuration = services.GetRequiredService<IConfiguration>();
        var email = configuration["AdminSeed:Email"]?.Trim();
        var password = configuration["AdminSeed:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var fullName = configuration["AdminSeed:FullName"]?.Trim();
        if (string.IsNullOrWhiteSpace(fullName))
        {
            fullName = "PayLink Administrator";
        }

        var phoneNumber = configuration["AdminSeed:PhoneNumber"]?.Trim();
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            phoneNumber = "+201000000000";
        }

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync(AdminRole))
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole(AdminRole));
            EnsureSuccess(roleResult, $"Could not create role '{AdminRole}'.");
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                PhoneNumber = phoneNumber,
                FullName = fullName,
                EmailConfirmed = true
            };

            var createResult = await userManager.CreateAsync(user, password);
            EnsureSuccess(createResult, "Admin seed user creation failed.");
        }

        if (!await userManager.IsInRoleAsync(user, AdminRole))
        {
            var addRoleResult = await userManager.AddToRoleAsync(user, AdminRole);
            EnsureSuccess(addRoleResult, "Could not assign Admin role to seeded user.");
        }
    }

    public static async Task SeedSampleAccountsAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var db = services.GetRequiredService<AccountsDbContext>();
        var now = DateTime.UtcNow;

        var sampleAccounts = new[]
        {
            new SampleAccountSeed("customer1@paylink.local", "PayLinkCustomer!2026", "Sara Hassan", "+201011111111", "Customer", null),
            new SampleAccountSeed("customer2@paylink.local", "PayLinkCustomer!2026", "Omar Adel", "+201022222222", "Customer", null),
            new SampleAccountSeed("agent1@paylink.local", "PayLinkAgent!2026", "Karim Nabil", "+201033333333", "Agent", "TERM-001"),
            new SampleAccountSeed("agent2@paylink.local", "PayLinkAgent!2026", "Mona Tarek", "+201044444444", "Agent", "TERM-002"),
            new SampleAccountSeed("support1@paylink.local", "PayLinkSupport!2026", "Hana Mostafa", "+201055555555", "SupportEmployee", null),
        };

        foreach (var entry in sampleAccounts)
        {
            if (!await roleManager.RoleExistsAsync(entry.Role))
            {
                var roleResult = await roleManager.CreateAsync(new IdentityRole(entry.Role));
                EnsureSuccess(roleResult, $"Could not create role '{entry.Role}'.");
            }

            var user = await userManager.FindByEmailAsync(entry.Email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    UserName = entry.Email,
                    Email = entry.Email,
                    PhoneNumber = entry.PhoneNumber,
                    FullName = entry.FullName,
                    EmailConfirmed = true
                };

                var createResult = await userManager.CreateAsync(user, entry.Password);
                EnsureSuccess(createResult, $"Sample seed user '{entry.Email}' creation failed.");
            }

            if (!await userManager.IsInRoleAsync(user, entry.Role))
            {
                var addRoleResult = await userManager.AddToRoleAsync(user, entry.Role);
                EnsureSuccess(addRoleResult, $"Could not assign '{entry.Role}' role to '{entry.Email}'.");
            }

            if (entry.Role == "Customer" && !await db.CustomerProfiles.AnyAsync(p => p.UserId == user.Id, cancellationToken))
            {
                db.CustomerProfiles.Add(CustomerProfile.Create(user.Id, now));
            }

            if (entry.Role == "Agent" && !await db.AgentProfiles.AnyAsync(p => p.UserId == user.Id, cancellationToken))
            {
                db.AgentProfiles.Add(AgentProfile.Create(user.Id, entry.TerminalCode!, now));
            }

            if (entry.Role is "Customer" or "Agent"
                && !await db.Wallets.AnyAsync(w => w.OwnerUserId == user.Id, cancellationToken))
            {
                db.Wallets.Add(Wallet.Create(user.Id, now));
            }
        }

        if (db.ChangeTracker.HasChanges())
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed record SampleAccountSeed(
        string Email,
        string Password,
        string FullName,
        string PhoneNumber,
        string Role,
        string? TerminalCode);

    private static void EnsureSuccess(IdentityResult result, string message)
    {
        if (result.Succeeded) return;
        var errors = string.Join("; ", result.Errors.Select(x => $"{x.Code}: {x.Description}"));
        throw new InvalidOperationException($"{message} {errors}");
    }
}
