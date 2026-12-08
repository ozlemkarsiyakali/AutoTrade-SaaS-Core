using AutoTrade.Application.Constants;
using AutoTrade.Domain.Entities;
using AutoTrade.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AutoTrade.Infrastructure.Seeds;

public static class AppDbContextSeed
{
    public static async Task SeedAsync(
        AppDbContext context,
        IPasswordHasher<User> passwordHasher,
        string? adminEmail,
        string? adminPassword)
    {
        var superAdminRole = await EnsureRoleAsync(context, "SuperAdmin", "Tam yetkili sistem yöneticisi");
        await EnsureRoleAsync(context, "Admin", "Yönetici rolü");
        await EnsureRoleAsync(context, "User", "Standart kullanıcı rolü");
        await context.SaveChangesAsync();

        // SuperAdmin rolüne tüm izinler
        var existingClaims = await context.Set<AppRoleClaim>()
            .Where(c => c.RoleId == superAdminRole.Id && !c.IsDeleted)
            .Select(c => c.ClaimValue)
            .ToListAsync();

        foreach (var permission in Permissions.GetAllPermissions())
        {
            if (!existingClaims.Contains(permission))
            {
                await context.Set<AppRoleClaim>().AddAsync(new AppRoleClaim
                {
                    RoleId = superAdminRole.Id,
                    ClaimType = "Permission",
                    ClaimValue = permission
                });
            }
        }
        await context.SaveChangesAsync();

        // İlk SuperAdmin kullanıcısı: e-posta ve şifre user-secrets'tan gelir, kodda YOK.
        if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
            return;

        var hasSuperAdmin = await context.Set<AppUserRole>()
            .AnyAsync(ur => ur.RoleId == superAdminRole.Id && !ur.IsDeleted);
        if (hasSuperAdmin)
            return; // zaten bir SuperAdmin var, şifreye dokunma

        var email = adminEmail.Trim().ToLowerInvariant();
        var user = await context.Set<User>().FirstOrDefaultAsync(u => u.Email == email);
        if (user == null)
        {
            user = new User
            {
                Id = Guid.NewGuid(),
                FirstName = "Sistem",
                LastName = "Yöneticisi",
                Email = email,
                IsActive = true
            };
            user.PasswordHash = passwordHasher.HashPassword(user, adminPassword);
            await context.Set<User>().AddAsync(user);
        }

        await context.Set<AppUserRole>().AddAsync(new AppUserRole
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            RoleId = superAdminRole.Id
        });
        await context.SaveChangesAsync();
    }

    private static async Task<AppRole> EnsureRoleAsync(AppDbContext context, string name, string description)
    {
        var role = await context.Set<AppRole>().FirstOrDefaultAsync(r => r.Name == name && !r.IsDeleted);
        if (role == null)
        {
            role = new AppRole { Id = Guid.NewGuid(), Name = name, Description = description };
            await context.Set<AppRole>().AddAsync(role);
        }
        return role;
    }
}