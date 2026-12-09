using System.Security.Claims;
using AutoTrade.Application.Interfaces;

namespace AutoTrade.API.Services;

public class CurrentUserService : ICurrentUserService
{
    private readonly IHttpContextAccessor _accessor;

    public CurrentUserService(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public Guid? UserId
    {
        get
        {
            var user = _accessor.HttpContext?.User;
            if (user == null)
                return null;

            foreach (var claimType in new[] { ClaimTypes.NameIdentifier, "sub", "nameid" })
            {
                var value = user.FindFirst(claimType)?.Value;
                if (Guid.TryParse(value, out var id))
                    return id;
            }

            return null;
        }
    }
}