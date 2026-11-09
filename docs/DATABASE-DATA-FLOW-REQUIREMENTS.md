# AI-FARM Database and Data Collection Requirements

Every operational feature follows: **User Action → Information Collected → Database Record → Increase/Decrease/Status Change → Related Module Update → Report/Dashboard Update**.

## Inventory
- Stock Received → `Stock in` → quantity increases.
- Stock Used/Wasted → `Stock out` or `Consumable used` → quantity decreases.
- Feed usage reduces the selected feed inventory item.
- Crop consumables such as fertilizer and pesticide reduce the selected inventory item.
- Inventory history is retained through `FarmOperationTransactions`.

### Inventory report
`GET /api/Operations/inventory/summary` returns starting quantity, additions, deductions, current quantity, calculated quantity, variance and reorder status for every inventory item.

## Crop lifecycle
`CropPlantings` maintains `InitialCount` and `CurrentCount`. Events are recorded as transactions: Planted, Loss, Harvest, Complete and Set count. Example: 1,000 → 100 lost → 900 current plants. Harvest also creates a `HarvestRecord`.

## Livestock lifecycle
`LivestockBatches` maintains `InitialCount` and `CurrentCount`. Events are: Stocked, Birth, Mortality, Sale, Transfer and Set count. Example: 200 → 5 mortality → 195. Birth now increases the current count and creates a transaction and livestock log.

## Purchase receiving
`POST /api/Operations/inventory/purchases/{id}/receive` receives a purchase into an inventory item. It increases inventory, changes the purchase to `Received`, and creates a linked `Stock in` transaction. Purchase history cannot be deleted.

## Audit rule
Current records represent the current state. Transactions represent what happened to reach that state. Operational history should be archived/cancelled/completed rather than deleted.

## Development checklist
For every new function define: what data is collected, who enters it, which record is created, which existing record changes, whether quantity increases/decreases, whether status changes, which module is affected, which audit transaction is created, and how reports use the result.
