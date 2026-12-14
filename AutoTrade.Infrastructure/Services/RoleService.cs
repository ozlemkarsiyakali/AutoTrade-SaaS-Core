using AutoTrade.Application.DTOs;
using AutoTrade.Application.Interfaces;
using AutoTrade.Domain.Entities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace AutoTrade.Infrastructure.Services;

public class RoleService : IRoleService
{
    private readonly IGenericRepository<AppRole> _roleRepository;
    private readonly IGenericRepository<AppRoleClaim> _roleClaimRepository;
    private readonly IGenericRepository<AppUserRole> _userRoleRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDistributedCache _cache;
    private readonly IPrivilegeGuard _privilegeGuard;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<RoleService> _logger;

    public RoleService(
        IGenericRepository<AppRole> roleRepository,
        IGenericRepository<AppRoleClaim> roleClaimRepository,
        IGenericRepository<AppUserRole> userRoleRepository,
        IUnitOfWork unitOfWork,
        IDistributedCache cache,
        IPrivilegeGuard privilegeGuard,
        ICurrentUserService currentUser,
        ILogger<RoleService> logger)
    {
        _roleRepository = roleRepository;
        _roleClaimRepository = roleClaimRepository;
        _userRoleRepository = userRoleRepository;
        _unitOfWork = unitOfWork;
        _cache = cache;
        _privilegeGuard = privilegeGuard;
        _currentUser = currentUser;
        _logger = logger;
    }

    public async Task<CustomResponseDto<List<RoleDto>>> GetAllRolesAsync()
    {
        var roles = await _roleRepository.GetAllAsync();
        var roleDtos = new List<RoleDto>();

        foreach (var role in roles)
        {
            var claims = await _roleClaimRepository.FindAsync(x => x.RoleId == role.Id && !x.IsDeleted);

            roleDtos.Add(new RoleDto
            {
                Id = role.Id,
                Name = role.Name,
                Description = role.Description,
                Permissions = claims.Select(c => c.ClaimValue).ToList()
            });
        }

        return CustomResponseDto<List<RoleDto>>.Success(200, roleDtos);
    }

    public async Task<CustomResponseDto<RoleDto>> GetRoleByIdAsync(Guid id)
    {
        var roles = await _roleRepository.FindAsync(x => x.Id == id && !x.IsDeleted);
        var role = roles.FirstOrDefault();

        if (role == null)
            return CustomResponseDto<RoleDto>.Fail(404, "Role not found.");

        var claims = await _roleClaimRepository.FindAsync(x => x.RoleId == id && !x.IsDeleted);

        var roleDto = new RoleDto
        {
            Id = role.Id,
            Name = role.Name,
            Description = role.Description,
            Permissions = claims.Select(c => c.ClaimValue).ToList()
        };

        return CustomResponseDto<RoleDto>.Success(200, roleDto);
    }

    public async Task<CustomResponseDto<RoleDto>> CreateRoleAsync(CreateRoleDto createRoleDto)
    {
        if (createRoleDto == null || string.IsNullOrWhiteSpace(createRoleDto.Name))
        {
            return CustomResponseDto<RoleDto>.Fail(400, "Rol adı boş olamaz.");
        }

        // Yetki kontrolü: geçersiz izin ya da sahip olunmayan izin olamaz
        var denied = await _privilegeGuard.CheckCanGrantPermissionsAsync(createRoleDto.Permissions);
        if (denied != null)
            return CustomResponseDto<RoleDto>.Fail(denied.Value.StatusCode, denied.Value.Message);

        // Mükerrer Rol İsmi Kontrolü
        var existingRoles = await _roleRepository.FindAsync(r =>
            r.Name.ToLower() == createRoleDto.Name.Trim().ToLower() && !r.IsDeleted);

        if (existingRoles.Any())
        {
            return CustomResponseDto<RoleDto>.Fail(400, $"'{createRoleDto.Name}' adında bir rol zaten mevcut.");
        }

        var newRole = new AppRole
        {
            Id = Guid.NewGuid(),
            Name = createRoleDto.Name.Trim(),
            Description = createRoleDto.Description,
        };

        await _roleRepository.AddAsync(newRole);

        if (createRoleDto.Permissions != null && createRoleDto.Permissions.Any())
        {
            foreach (var permission in createRoleDto.Permissions.Distinct())
            {
                await _roleClaimRepository.AddAsync(new AppRoleClaim
                {
                    RoleId = newRole.Id,
                    ClaimType = "Permission",
                    ClaimValue = permission
                });
            }
        }

        await _unitOfWork.CommitAsync();

        var roleDto = new RoleDto
        {
            Id = newRole.Id,
            Name = newRole.Name,
            Description = newRole.Description,
            Permissions = createRoleDto.Permissions?.Distinct().ToList() ?? new List<string>()
        };

        return CustomResponseDto<RoleDto>.Success(201, roleDto);
    }

    public async Task<CustomResponseDto<NoContentDto>> UpdateRoleAsync(UpdateRoleDto updateRoleDto)
    {
        var roles = await _roleRepository.FindAsync(x => x.Id == updateRoleDto.Id && !x.IsDeleted);
        var role = roles.FirstOrDefault();

        if (role == null)
            return CustomResponseDto<NoContentDto>.Fail(404, "Role not found.");

        // Yetki kontrolü 1: mevcut rol, çağıranın sahip olmadığı izinler içeriyorsa dokunamaz
        var deniedManage = await _privilegeGuard.CheckCanManageRolesAsync(new[] { role.Id });
        if (deniedManage != null)
            return CustomResponseDto<NoContentDto>.Fail(deniedManage.Value.StatusCode, deniedManage.Value.Message);

        // Yetki kontrolü 2: yeni izin listesi geçerli ve çağıranın izinlerinin alt kümesi olmalı
        var deniedGrant = await _privilegeGuard.CheckCanGrantPermissionsAsync(updateRoleDto.Permissions);
        if (deniedGrant != null)
            return CustomResponseDto<NoContentDto>.Fail(deniedGrant.Value.StatusCode, deniedGrant.Value.Message);

        // Rol güncellemede mükerrer isim kontrolü (Kendi ID'si hariç)
        var nameCheck = await _roleRepository.FindAsync(r =>
            r.Id != updateRoleDto.Id &&
            r.Name.ToLower() == updateRoleDto.Name.Trim().ToLower() &&
            !r.IsDeleted);

        if (nameCheck.Any())
        {
            return CustomResponseDto<NoContentDto>.Fail(400, $"'{updateRoleDto.Name}' adında başka bir rol zaten mevcut.");
        }

        role.Name = updateRoleDto.Name.Trim();
        role.Description = updateRoleDto.Description;
        role.UpdatedAt = DateTime.UtcNow;

        // Mevcut claim'leri pasife al (Soft Delete)
        var existingClaims = await _roleClaimRepository.FindAsync(x => x.RoleId == role.Id && !x.IsDeleted);
        foreach (var claim in existingClaims)
        {
            claim.IsDeleted = true;
            claim.UpdatedAt = DateTime.UtcNow;
            _roleClaimRepository.Update(claim);
        }

        // Yeni izinleri ekle
        if (updateRoleDto.Permissions != null)
        {
            foreach (var permission in updateRoleDto.Permissions.Distinct())
            {
                await _roleClaimRepository.AddAsync(new AppRoleClaim
                {
                    RoleId = role.Id,
                    ClaimType = "Permission",
                    ClaimValue = permission
                });
            }
        }

        _roleRepository.Update(role);
        await _unitOfWork.CommitAsync();

        await InvalidateUsersCacheByRoleIdAsync(role.Id);

        return CustomResponseDto<NoContentDto>.Success(204);
    }

    public async Task<CustomResponseDto<NoContentDto>> DeleteRoleAsync(Guid id)
    {
        var role = await _roleRepository.GetByIdAsync(id);
        if (role == null || role.IsDeleted)
            return CustomResponseDto<NoContentDto>.Fail(404, "Role not found.");

        // Yetki kontrolü: sizden daha yetkili bir rol silinemez
        var denied = await _privilegeGuard.CheckCanManageRolesAsync(new[] { id });
        if (denied != null)
            return CustomResponseDto<NoContentDto>.Fail(denied.Value.StatusCode, denied.Value.Message);

        role.IsDeleted = true;
        role.UpdatedAt = DateTime.UtcNow;

        _roleRepository.Update(role);
        await _unitOfWork.CommitAsync();

        await InvalidateUsersCacheByRoleIdAsync(id);

        return CustomResponseDto<NoContentDto>.Success(204);
    }

    public async Task<CustomResponseDto<NoContentDto>> AssignRoleToUserAsync(AssignRoleToUserDto assignRoleToUserDto)
    {
        // Kural: kimse kendi rollerini değiştiremez
        if (assignRoleToUserDto.UserId == _currentUser.UserId)
            return CustomResponseDto<NoContentDto>.Fail(403, "Kendi rollerinizi değiştiremezsiniz.");

        var newRoleIds = assignRoleToUserDto.RoleIds.Distinct().ToList();
        var existingUserRoles = await _userRoleRepository.FindAsync(x => x.UserId == assignRoleToUserDto.UserId && !x.IsDeleted);

        // Kural: verilecek roller çağıranın izinlerini aşamaz
        var denied = await _privilegeGuard.CheckCanManageRolesAsync(newRoleIds);
        // Kural: hedef kullanıcının mevcut rolleri de çağıranı aşamaz (sizden yetkili birinin rolünü alamazsınız)
        denied ??= await _privilegeGuard.CheckCanManageRolesAsync(existingUserRoles.Select(x => x.RoleId), mustExist: false);
        if (denied != null)
            return CustomResponseDto<NoContentDto>.Fail(denied.Value.StatusCode, denied.Value.Message);

        foreach (var userRole in existingUserRoles)
        {
            userRole.IsDeleted = true;
            userRole.UpdatedAt = DateTime.UtcNow;
            _userRoleRepository.Update(userRole);
        }

        foreach (var roleId in newRoleIds)
        {
            await _userRoleRepository.AddAsync(new AppUserRole
            {
                Id = Guid.NewGuid(),
                UserId = assignRoleToUserDto.UserId,
                RoleId = roleId
            });
        }

        await _unitOfWork.CommitAsync();

        await InvalidateUserCacheAsync(assignRoleToUserDto.UserId);

        return CustomResponseDto<NoContentDto>.Success(204);
    }

    public async Task<CustomResponseDto<List<string>>> GetUserPermissionsAsync(Guid userId)
    {
        string cacheKey = $"user_permissions:{userId}";

        // 1. Önbellek (Redis). Ulaşılamazsa sessizce veritabanına düşeriz; önbellek zorunlu değildir.
        try
        {
            var cachedData = await _cache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cachedData))
            {
                var permissionsFromCache = JsonSerializer.Deserialize<List<string>>(cachedData);
                return CustomResponseDto<List<string>>.Success(200, permissionsFromCache ?? new());
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "İzin önbelleği okunamadı, veritabanından okunuyor. UserId: {UserId}", userId);
        }

        // 2. Veritabanı
        var userRoles = await _userRoleRepository.FindAsync(ur => ur.UserId == userId && !ur.IsDeleted);
        var userRoleIds = userRoles.Select(ur => ur.RoleId).ToList();

        var allClaims = await _roleClaimRepository.FindAsync(rc => userRoleIds.Contains(rc.RoleId) && !rc.IsDeleted);
        var permissions = allClaims.Select(rc => rc.ClaimValue).Distinct().ToList();

        // 3. Önbelleğe yazmayı dene (başarısız olursa yok say)
        try
        {
            var cacheOptions = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24)
            };
            await _cache.SetStringAsync(cacheKey, JsonSerializer.Serialize(permissions), cacheOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "İzin önbelleğine yazılamadı. UserId: {UserId}", userId);
        }

        return CustomResponseDto<List<string>>.Success(200, permissions);
    }

    private async Task InvalidateUsersCacheByRoleIdAsync(Guid roleId)
    {
        var affectedUserRoles = await _userRoleRepository.FindAsync(ur => ur.RoleId == roleId && !ur.IsDeleted);
        var affectedUserIds = affectedUserRoles.Select(ur => ur.UserId).Distinct().ToList();

        foreach (var userId in affectedUserIds)
        {
            await InvalidateUserCacheAsync(userId);
        }
    }

    // Önbellek temizlenemezse hata sayılmaz: Redis zaten kapalıysa eski kayıt okunamaz,
    // Redis'in açılışında kayıtlar süreleri dolana kadar kalabilir (en çok 24 saat).
    private async Task InvalidateUserCacheAsync(Guid userId)
    {
        try
        {
            await _cache.RemoveAsync($"user_permissions:{userId}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "İzin önbelleği temizlenemedi. UserId: {UserId}", userId);
        }
    }
}