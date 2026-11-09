# AI FARM - Operations backend

The dashboard modules below are now connected to SQL Server through `OperationsController`:

- Crop Lifecycle: varieties, planting, growth stage, treatment/activity log, health observations and harvests.
- Livestock: batches, health records, breeding, vaccinations, feed/mortality logs and production.
- Inventory: stock, stock usage, suppliers, purchase requests/orders and operating costs.
- Tasks: create/assign tasks, status changes, completion history and deletion.

All records are scoped to the logged-in user's `FarmId` and protected by the permission system.

## Database

These new models require a new EF Core migration. For the development database, run:

```powershell
.\RESET-DEV-DATABASE-AND-RUN.ps1
```

The script creates a fresh `InitialCreate` migration and updates `FarmManagementDB`.

Do not use the reset script against a production database because it deletes the development database and its data.

## Audited inventory, crop, and livestock transactions

Operational changes append a `FarmOperationTransactions` row. Stock and count
changes update the current item/batch/planting in the same request; the ledger
row is retained for history. Feed, fertilizer, pesticide, and general stock
usage deduct inventory and reject quantities greater than available stock.

| User action | Information collected | Database record | Quantity / status change | Related module update | Report / dashboard update |
| --- | --- | --- | --- | --- | --- |
| Receive stock or issue stock out | Item, direction, quantity, date, supplier/reason, notes | `FarmOperationTransactions` linked to `InventoryItems` | Inventory quantity increases or decreases; stock cannot go below zero | Inventory item balance and reorder status refresh | Inventory movement log, stock chart, and activity trend |
| Plant or correct a crop count | Crop, field, opening/current plant count, date | `CropPlantings` and `FarmOperationTransactions` | Initial/current plant count is set | Growth-stage board and planting schedule refresh | Crop register and planting/event exports |
| Record crop loss, harvest, or completion | Planting, event, plant count, date, reason; harvest yield and unit when harvested | `FarmOperationTransactions`; harvests also append `HarvestRecords` | Loss/harvest decreases current plants; zero plants becomes depleted/completed; completion closes lifecycle | Planting status and remaining count refresh | Crop event log, harvest table, growth-stage chart, and crop exports |
| Record livestock mortality, sale, or transfer | Batch, event, animal count, date, destination/reason | `FarmOperationTransactions` and `LivestockLogs` | Current herd count decreases; zero count marks depleted/transferred | Batch tile and active herd totals refresh | Livestock event log, status chart, and activity trend |
| Use feed, fertilizer, pesticide, or other stock | Inventory item, amount/unit, date, purpose, related batch/planting, authenticated user | `FarmOperationTransactions` plus `InventoryUsages`; feed also appends `LivestockLogs`, crop treatment appends `CropActivities` | Inventory quantity decreases atomically; insufficient stock is rejected | Feed/treatment log and inventory balance refresh | Usage history, low-stock status/chart, and activity trend |

Legacy crop or livestock rows keep a null count because their old free-text
sizes cannot be trusted as numeric balances. Use **Set current count** once
before recording losses, harvests, mortality, sales, or transfers for those
rows. Archived plantings and herds remain in the database; they are excluded
from active stage/batch totals, not deleted.

### Repair an existing legacy database without resetting it

If `FarmManagementDB` already contains the older farm tables, do not run
`dotnet ef database update` against the current migration history: the
operations migration also creates tables that may already exist with legacy
schemas. From this folder, apply the idempotent repair script instead:

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -d FarmManagementDB -E -b -i .\REPAIR-LEGACY-OPERATIONS-SCHEMA.sql
```

The script creates only missing operations tables and adds the current
inventory `Reorder` column using existing `ReorderLevel` values, the audit
transaction table, and nullable lifecycle-count fields. The legacy
`ReorderLevel` column receives a default so new API stock rows can be inserted.
It does not drop or rename existing tables or data. Legacy crop/herd counts
remain unknown until explicitly reconciled. Run it only against the intended
development database.
