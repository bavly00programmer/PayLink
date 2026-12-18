using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

    private static void EnsureSuccess(IdentityResult result, string message)
    {
        if (result.Succeeded) return;
        var errors = string.Join("; ", result.Errors.Select(x => $"{x.Code}: {x.Description}"));
        throw new InvalidOperationException($"{message} {errors}");
    }
}
