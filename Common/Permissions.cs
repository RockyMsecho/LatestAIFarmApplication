namespace FarmManagement.API.Common
{
    /// <summary>
    /// Every permission your API checks. This replaces `[Authorize(Roles =
    /// "Owner,Manager")]` scattered across controllers with
    /// `[Authorize(Policy = Permissions.ZonesCreate)]`.
    ///
    /// The difference matters once you have more than a handful of roles: with
    /// role-string checks, adding a new role ("Supervisor", say) means
    /// re-reading every controller to see which `Authorize(Roles = ...)`
    /// lists need it added. With permissions, you add one row to the seed
    /// matrix in RbacSeeder and every endpoint that checks "zones.view"
    /// automatically respects it - no controller code changes.
    ///
    /// Naming convention: "resource.action", lowercase. Keep it flat - you
    /// don't need a hierarchy for a project this size.
    /// </summary>
    public static class Permissions
    {
        public const string RolesPermissionsManage = "roles.permissions.manage";

        public const string UsersView = "users.view";
        public const string UsersCreate = "users.create";
        public const string UsersUpdateRole = "users.updateRole";
        public const string UsersUpdateStatus = "users.updateStatus";

        public const string FarmsCreate = "farms.create";
        public const string FarmsView = "farms.view";

        public const string GreenhousesCreate = "greenhouses.create";
        public const string GreenhousesView = "greenhouses.view";

        public const string ZonesCreate = "zones.create";
        public const string ZonesView = "zones.view";
        public const string ZonesUpdate = "zones.update";
        public const string ZonesDelete = "zones.delete";

        public const string ShiftsManage = "shifts.manage";
        public const string ShiftsViewTeam = "shifts.viewTeam";

        public const string ReportsCreate = "reports.create";
        public const string ReportsView = "reports.view";
        public const string ReportsRecommend = "reports.recommend";
        public const string ReportsApprove = "reports.approve";

        public const string OperationsView = "operations.view";
        public const string CropManage = "crops.manage";
        public const string LivestockManage = "livestock.manage";
        public const string InventoryManage = "inventory.manage";
        public const string TasksManage = "tasks.manage";

        // Finer-grained permissions so field staff can do their own work without
        // being given full management of a whole area.
        public const string ReportsExport = "reports.export";            // download farm PDFs / reports
        public const string TasksUpdateStatus = "tasks.updateStatus";    // move an assigned task along (Pending -> Completed)
        public const string CropRecord = "crops.record";                 // log crop activities, observations, harvests
        public const string LivestockRecord = "livestock.record";        // log daily livestock records, production, feed use, health notes
        public const string InventoryUse = "inventory.use";              // record stock being used
        public const string FieldsManage = "fields.manage";              // add fields and change a field's status
        public const string AssetsManage = "assets.manage";              // add equipment and change its status

        /// <summary>
        /// Every permission that exists. The seeder inserts one Permission row
        /// per entry here - add a new permission by adding it here, nowhere
        /// else.
        /// </summary>
        public static readonly string[] All =
        {
            RolesPermissionsManage, UsersView, UsersCreate, UsersUpdateRole, UsersUpdateStatus,
            FarmsCreate, FarmsView,
            GreenhousesCreate, GreenhousesView,
            ZonesCreate, ZonesView, ZonesUpdate, ZonesDelete,
            ShiftsManage, ShiftsViewTeam,
            ReportsCreate, ReportsView, ReportsRecommend, ReportsApprove,
            OperationsView, CropManage, LivestockManage, InventoryManage, TasksManage,
            ReportsExport, TasksUpdateStatus, CropRecord, LivestockRecord, InventoryUse, FieldsManage, AssetsManage
        };

        /// <summary>Plain-English text shown on the Roles screen.</summary>
        public static readonly Dictionary<string, string> Descriptions = new()
        {
            [RolesPermissionsManage] = "Change what each role is allowed to do",
            [UsersView] = "See the list of users",
            [UsersCreate] = "Add new users",
            [UsersUpdateRole] = "Change a user's role",
            [UsersUpdateStatus] = "Activate or deactivate users",
            [FarmsCreate] = "Create and edit the farm record",
            [FarmsView] = "See farm details",
            [GreenhousesCreate] = "Add greenhouses",
            [GreenhousesView] = "See greenhouses",
            [ZonesCreate] = "Add zones",
            [ZonesView] = "See zones",
            [ZonesUpdate] = "Edit zones",
            [ZonesDelete] = "Delete zones",
            [ShiftsManage] = "Clock in and out",
            [ShiftsViewTeam] = "See everyone's shifts",
            [ReportsCreate] = "Submit reports",
            [ReportsView] = "See all reports",
            [ReportsRecommend] = "Add recommendations to reports",
            [ReportsApprove] = "Approve or reject reports",
            [OperationsView] = "See crops, livestock, inventory, tasks, fields and assets",
            [CropManage] = "Full crop management: varieties, plantings, stages, deleting records",
            [LivestockManage] = "Full livestock management: batches, vaccinations, breeding, sales, transfers",
            [InventoryManage] = "Full inventory management: items, suppliers, purchases, costs",
            [TasksManage] = "Create, assign and delete tasks, and change any task's status",
            [ReportsExport] = "Download farm PDFs and reports",
            [TasksUpdateStatus] = "Update the status of tasks assigned to you",
            [CropRecord] = "Record crop activities, observations and harvests",
            [LivestockRecord] = "Record daily livestock logs, production, feed use and health notes",
            [InventoryUse] = "Record stock that was used",
            [FieldsManage] = "Add fields and change a field's status",
            [AssetsManage] = "Add equipment and change its status"
        };
    }
}
