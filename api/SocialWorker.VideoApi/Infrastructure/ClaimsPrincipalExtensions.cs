using System.Security.Claims;

namespace SocialWorker.VideoApi.Infrastructure;

public static class ClaimsPrincipalExtensions
{
    public static bool TryGetUserId(this ClaimsPrincipal? principal, out Guid userId)
    {
        userId = Guid.Empty;
        if (principal is null)
        {
            return false;
        }

        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub")
            ?? principal.FindFirstValue("nameid");

        return Guid.TryParse(raw, out userId) && userId != Guid.Empty;
    }
}
