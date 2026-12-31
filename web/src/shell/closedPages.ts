import { matchPath } from 'react-router';
import { isAllowedSomewhere, type Account, type Permission } from '../api/session';
import { PROGRAMS_ADDRESS } from '../features/inspections/programs';
import { navigationFor } from './navigation';

/** Every right. A new one that is missing here fails the type check. */
const EVERY_RIGHT = {
  ManageMembers: true, ManageOrgSettings: true, ViewMembers: true, AssignRoles: true, ViewTeams: true, ManageTeams: true, ManageCategories: true,
  ImportData: true, ViewLocations: true, ManageLocations: true, ViewAssets: true, ManageAssets: true, ManageLabels: true, ViewAssetNames: true,
  CreateRequests: true, ViewWorkOrders: true, ManageWorkOrders: true, ManageSla: true, ViewReports: true, ManagePersonalData: true,
  DecideQualityHolds: true, ViewStock: true, ViewStockCosts: true, ReceiveStock: true, IssueStock: true, TransferStock: true, CountStock: true,
  ManageParts: true, ViewVendors: true, ManageVendors: true,
  RequestPurchases: true, ApprovePurchases: true, ManagePurchases: true, ManageCosts: true,
  HandleIncidents: true, ManageVisitors: true, RequestWorkPermits: true, ApproveWorkPermits: true, StartWorkPermits: true, ApproveEnvironmentLimits: true,
  ViewLiveLocations: true,
  ManageIntegrations: true,
} as const satisfies Record<Permission, true>;

/** The server lets these people read what stands in the menu only for those who change it. The page shows them no button. */
const READ_BY_LINK: Readonly<Record<string, Permission>> = {
  '/admin/categories': 'ViewAssets',
  '/admin/request-catalog': 'ViewLocations',
  '/scan': 'ViewLocations',
  [PROGRAMS_ADDRESS]: 'ViewWorkOrders',
};

const addressesOf = (account: Account) => navigationFor(account).flatMap(({ items }) => items.map(({ href }) => href));

/** Whether the address belongs to an entry that the menu of this person does not have. The server refuses its data as well. */
export function isClosedPage(account: Account, pathname: string): boolean {
  const all = (Object.keys(EVERY_RIGHT) as Permission[]).map((permission) => ({ permission, facilityIds: null }));
  const own = addressesOf(account);
  return addressesOf({ ...account, permissions: all }).some((href) => {
    const reading = READ_BY_LINK[href];
    return matchPath(href, pathname) !== null && !own.includes(href) && !(reading && isAllowedSomewhere(account, reading));
  });
}
