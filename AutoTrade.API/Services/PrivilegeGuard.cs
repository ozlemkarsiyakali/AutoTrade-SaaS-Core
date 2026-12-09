using AutoTrade.Application.Constants;
using AutoTrade.Application.Interfaces;
using AutoTrade.Domain.Entities;

namespace AutoTrade.Infrastructure.Services;

public class PrivilegeGuard : IPrivilegeGuard
{
    private readonly ICurrentUserService _currentUser;
    private readonly IGenericRepository<AppRole> _roleRepository;
    private readonly IGenericRepository<AppRoleClaim> _roleClaimRepository;
    private readonly IGenericRepository<AppUserRole> _userRoleRepository;

    public PrivilegeGuard(
        ICurrentUserService currentUser,
        IGenericRepository<AppRole> roleRepository,
        IGenericRepository<AppRoleClaim> roleClaimRepository,
        IGenericRepository<AppUserRole> userRoleRepository)
    {
        _currentUser = currentUser;
        _roleRepository = roleRepository;
        _roleClaimRepository = roleClaimRepository;
        _userRoleRepository = userRoleRepository;
    }

    public async Task<(int StatusCode, string Message)?> CheckCanGrantPermissionsAsync(IEnumerable<string>? permissions)
    {
        var requested = (permissions ?? Enumerable.Empty<string>()).Distinct().ToList();
        if (requested.Count == 0)
            return null;

        var known = Permissions.GetAllPermissions().ToHashSet();
        var unknown = requested.Where(p => !known.Contains(p)).ToList();
        if (unknown.Count > 0)
            return (400, $"Geçersiz izin(ler): {string.Join(", ", unknown)}");

        var mine = await GetCallerPermissionsAsync();
        var missing = requested.Where(p => !mine.Contains(p)).ToList();
        if (missing.Count > 0)
            return (403, $"Sahip olmadığınız izinleri veremezsiniz: {string.Join(", ", missing)} [DEBUG caller={_currentUser.UserId}, mine={mine.Count}]");


        return null;
    }

    public async Task<(int StatusCode, string Message)?> CheckCanManageRolesAsync(IEnumerable<Guid> roleIds, bool mustExist = true)
    {
        var ids = roleIds.Distinct().ToList();
        if (ids.Count == 0)
            return null;

        var roles = await _roleRepository.FindAsync(r => ids.Contains(r.Id) && !r.IsDeleted);
        if (mustExist && roles.Count != ids.Count)
            return (404, "Belirtilen rollerden biri bulunamadı.");

        var foundIds = roles.Select(r => r.Id).ToList();
        var claims = await _roleClaimRepository.FindAsync(c => foundIds.Contains(c.RoleId) && !c.IsDeleted);
        var rolePermissions = claims.Select(c => c.ClaimValue).Distinct().ToList();

        var mine = await GetCallerPermissionsAsync();
        var missing = rolePermissions.Where(p => !mine.Contains(p)).ToList();
        if (missing.Count > 0)
            return (403, "Sizden daha yetkili bir role müdahale edemezsiniz.");

        return null;
    }

    private async Task<HashSet<string>> GetCallerPermissionsAsync()
    {
        var callerId = _currentUser.UserId;
        if (callerId == null)
            return new HashSet<string>();

        var id = callerId.Value;
        var userRoles = await _userRoleRepository.FindAsync(ur => ur.UserId == id && !ur.IsDeleted);
        var roleIds = userRoles.Select(ur => ur.RoleId).ToList();

        var activeRoles = await _roleRepository.FindAsync(r => roleIds.Contains(r.Id) && !r.IsDeleted);
        var activeIds = activeRoles.Select(r => r.Id).ToList();

        var claims = await _roleClaimRepository.FindAsync(c => activeIds.Contains(c.RoleId) && !c.IsDeleted);
        return claims.Select(c => c.ClaimValue).ToHashSet();
    }
}