# Roles and permissions

Created by `tools/reference.sh`. Do not edit it by hand.

A role is given for one facility or for the whole organization. Everything that is not marked is denied.

| Permission | OrgAdmin | FacilityAdmin | Planner | Technician | Requester | StoreKeeper | Purchaser | SecurityGuard |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `ManageMembers` | yes | – | – | – | – | – | – | – |
| `ManageOrgSettings` | yes | – | – | – | – | – | – | – |
| `ViewMembers` | yes | yes | – | – | – | – | – | – |
| `AssignRoles` | yes | yes | – | – | – | – | – | – |
| `ViewTeams` | yes | yes | yes | – | – | – | – | – |
| `ManageTeams` | yes | yes | – | – | – | – | – | – |
| `ManageCategories` | yes | – | – | – | – | – | – | – |
| `ImportData` | yes | – | – | – | – | – | – | – |
| `ViewLocations` | yes | yes | yes | yes | – | yes | yes | yes |
| `ManageLocations` | yes | yes | – | – | – | – | – | – |
| `ViewAssets` | yes | yes | yes | yes | – | – | – | – |
| `ManageAssets` | yes | yes | yes | – | – | – | – | – |
| `ManageLabels` | yes | yes | yes | – | – | – | – | – |
| `ViewAssetNames` | yes | yes | yes | yes | yes | yes | yes | yes |
| `CreateRequests` | yes | yes | yes | yes | yes | yes | yes | yes |
| `ViewWorkOrders` | yes | yes | yes | yes | – | – | – | – |
| `ManageWorkOrders` | yes | yes | yes | – | – | – | – | – |
| `ManageSla` | yes | – | – | – | – | – | – | – |
| `ViewReports` | yes | yes | yes | – | – | – | – | – |
| `ManagePersonalData` | yes | – | – | – | – | – | – | – |
| `DecideQualityHolds` | yes | yes | – | – | – | – | – | – |
| `ViewStock` | yes | yes | yes | yes | – | yes | yes | – |
| `ViewStockCosts` | yes | yes | yes | – | – | yes | yes | – |
| `ReceiveStock` | yes | yes | – | – | – | yes | – | – |
| `IssueStock` | yes | yes | – | – | – | yes | – | – |
| `TransferStock` | yes | yes | – | – | – | yes | – | – |
| `CountStock` | yes | yes | – | – | – | yes | – | – |
| `ManageParts` | yes | yes | – | – | – | – | – | – |
| `ViewVendors` | yes | yes | yes | – | – | – | yes | – |
| `ManageVendors` | yes | yes | – | – | – | – | yes | – |
| `RequestPurchases` | yes | yes | yes | yes | – | yes | yes | – |
| `ManagePurchases` | yes | yes | – | – | – | – | yes | – |
| `ApprovePurchases` | yes | yes | – | – | – | – | – | – |
| `ManageCosts` | yes | yes | – | – | – | – | – | – |
| `HandleIncidents` | yes | – | – | – | – | – | – | yes |
| `ManageVisitors` | yes | yes | – | – | – | – | – | yes |
| `RequestWorkPermits` | yes | yes | yes | yes | – | – | – | – |
| `ApproveWorkPermits` | yes | yes | – | – | – | – | – | – |
| `StartWorkPermits` | yes | yes | yes | yes | – | – | – | – |
| `ApproveEnvironmentLimits` | yes | yes | – | – | – | – | – | – |
| `ViewLiveLocations` | yes | – | – | – | – | – | – | – |
| `ManageIntegrations` | yes | – | – | – | – | – | – | – |
