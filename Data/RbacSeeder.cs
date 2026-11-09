using FarmManagement.API.Common;
using FarmManagement.API.Models;
using Microsoft.EntityFrameworkCore;

namespace FarmManagement.API.Data
{
    /// <summary>
    /// Creates the Role and Permission rows and links them, matching the
    /// behaviour your project had before this change (Owner could do
    /// everything, Manager could do everything except delete a zone, staff
    /// could view but not create/edit/delete).
    ///
    /// Safe to run on every startup - it only inserts what's missing, so it
    /// won't duplicate rows. Default role/permission links are only created for
    /// new roles and newly introduced permissions, so permissions revoked via
    /// the Roles screen stay revoked across restarts.
    /// </summary>
    public static class RbacSeeder
    {
        private static readonly Dictionary<string, string[]> RolePermissions = new()
        {
            [Roles.Owner] = Permissions.All, // everything, including role/permission management

            [Roles.Manager] = new[]
            {
                Permissions.UsersView, Permissions.UsersCreate,
                Permissions.UsersUpdateRole, Permissions.UsersUpdateStatus,
                Permissions.FarmsCreate, Permissions.FarmsView,
                Permissions.GreenhousesCreate, Permissions.GreenhousesView,
                Permissions.ZonesCreate, Permissions.ZonesView, Permissions.ZonesUpdate,
                Permissions.ShiftsManage, Permissions.ShiftsViewTeam,
                Permissions.ReportsView, Permissions.ReportsRecommend, Permissions.ReportsApprove,
                Permissions.OperationsView, Permissions.CropManage, Permissions.LivestockManage, Permissions.InventoryManage, Permissions.TasksManage,
                Permissions.ReportsExport, Permissions.TasksUpdateStatus, Permissions.CropRecord, Permissions.LivestockRecord,
                Permissions.InventoryUse, Permissions.FieldsManage, Permissions.AssetsManage
            },

            [Roles.Worker] = new[]
            {
                Permissions.FarmsView, Permissions.GreenhousesView, Permissions.ZonesView, Permissions.OperationsView,
                Permissions.ShiftsManage, Permissions.ReportsCreate,
                Permissions.TasksUpdateStatus, Permissions.CropRecord, Permissions.LivestockRecord, Permissions.InventoryUse
            },

            [Roles.Agronomist] = new[]
            {
                Permissions.FarmsView, Permissions.GreenhousesView, Permissions.ZonesView,
                Permissions.ShiftsManage,
                Permissions.ReportsView, Permissions.ReportsRecommend, Permissions.OperationsView, Permissions.CropManage,
                Permissions.ReportsCreate, Permissions.TasksUpdateStatus, Permissions.CropRecord, Permissions.FieldsManage
            },

            [Roles.Technician] = new[]
            {
                Permissions.FarmsView, Permissions.GreenhousesView, Permissions.ZonesView, Permissions.OperationsView,
                Permissions.ShiftsManage, Permissions.ReportsCreate,
                Permissions.TasksUpdateStatus, Permissions.InventoryUse, Permissions.AssetsManage
            }
        };

        public static async Task SeedAsync(ApplicationDbContext context, CancellationToken ct = default)
        {
            var existingPermissions = await context.Permissions.ToDictionaryAsync(p => p.Name, ct);
            var newPermissionNames = new HashSet<string>();

            foreach (var name in Permissions.All)
            {
                if (!existingPermissions.ContainsKey(name))
                {
                    var permission = new Permission { Name = name, Description = Permissions.Descriptions.GetValueOrDefault(name) };
                    context.Permissions.Add(permission);
                    existingPermissions[name] = permission;
                    newPermissionNames.Add(name);
                }
            }

            // Fill in plain-English descriptions on rows created before they existed.
            foreach (var (name, text) in Permissions.Descriptions)
                if (existingPermissions.TryGetValue(name, out var row) && string.IsNullOrEmpty(row.Description))
                    row.Description = text;

            await context.SaveChangesAsync(ct);

            var existingRoles = await context.Roles
                .Include(r => r.Permissions)
                .ToDictionaryAsync(r => r.Name, ct);

            var newRoleNames = new HashSet<string>();

            foreach (var roleName in Roles.All)
            {
                if (!existingRoles.ContainsKey(roleName))
                {
                    var role = new Role { Name = roleName };
                    context.Roles.Add(role);
                    existingRoles[roleName] = role;
                    newRoleNames.Add(roleName);
                }
            }

            await context.SaveChangesAsync(ct);

            foreach (var (roleName, permissionNames) in RolePermissions)
            {
                var role = existingRoles[roleName];
                var alreadyLinked = role.Permissions.Select(p => p.Name).ToHashSet();

                // Defaults are applied only to brand-new roles and to permissions
                // introduced in this run. Re-adding every missing default on each
                // startup would silently undo permissions an Owner revoked on the
                // Roles screen. The Owner role always keeps everything.
                var isNewRole = newRoleNames.Contains(roleName);
                var isOwner = roleName == Roles.Owner;

                foreach (var permissionName in permissionNames)
                {
                    if (alreadyLinked.Contains(permissionName)) continue;

                    if (isNewRole || isOwner || newPermissionNames.Contains(permissionName))
                        role.Permissions.Add(existingPermissions[permissionName]);
                }
            }

            await context.SaveChangesAsync(ct);
        }
    }
}
