using FarmManagement.API.Common;
using FarmManagement.API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace FarmManagement.API.Authorization
{
    /// <summary>
    /// Runs for every request against an endpoint that requires a PermissionRequirement.
    ///
    /// It checks the DATABASE, not the permission claims inside the sign-in token. That means:
    ///  - when the Owner changes a role's permissions, the change applies on the very next request,
    ///    with no need to sign out and in;
    ///  - when a user is deactivated or moved to another role, it applies immediately too.
    /// Cost: one small indexed query per protected request, which is fine at farm scale.
    /// </summary>
    public class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly ApplicationDbContext _db;

        public PermissionAuthorizationHandler(ApplicationDbContext db) => _db = db;

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PermissionRequirement requirement)
        {
            var userId = context.User.GetUserId();
            if (userId is null) return;

            var allowed = await _db.Users.AsNoTracking().AnyAsync(u =>
                u.Id == userId.Value &&
                u.IsActive &&
                u.Role != null &&
                u.Role.Permissions.Any(p => p.Name == requirement.Permission));

            if (allowed)
                context.Succeed(requirement);
        }
    }
}
