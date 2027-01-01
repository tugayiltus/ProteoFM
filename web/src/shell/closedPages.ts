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

/** Forms and sections that no menu entry names. The page that leads to them shows the link only with this right. */
const OPENED_WITH: Readonly<Record<string, Permission>> = {
  '/assets/new': 'ManageAssets',
  '/budgets/annual/new': 'ManageCosts',
  '/channels/new': 'ManageWorkOrders',
  '/cleaning/programs/new': 'ManageWorkOrders',
  '/dashboards/new': 'ViewReports',
  '/environment/obligations/new': 'ManageWorkOrders',
  '/inspection-programs/new': 'ManageWorkOrders',
  '/integrations/deliveries': 'ManageIntegrations',
  '/integrations/events': 'ManageIntegrations',
  '/integrations/people': 'ManageIntegrations',
  '/integrations/sku-reviews': 'ManageIntegrations',
  '/maintenance/plans/new': 'ManageWorkOrders',
  '/measurements/new': 'ManageWorkOrders',
  '/meters/new': 'ManageWorkOrders',
  '/parts/new': 'ManageParts',
  '/purchasing/offers': 'ManagePurchases',
  '/purchasing/offers/new': 'ManagePurchases',
  '/purchasing/orders/new': 'ManagePurchases',
  '/reports/critical-assets': 'ViewReports',
  '/security/routes/new': 'ManageWorkOrders',
  '/vendors/new': 'ManageVendors',
};

/** Sections without a menu entry of their own, with the entry that leads to them. The server asks for the same rights at both. */
const SECTIONS: Readonly<Record<string, string>> = {
  '/admin/request-routing/preview': '/admin/request-routing',
  '/assets/critical': '/assets',
  '/assets/transfers': '/assets',
  '/budgets': '/costs',
  '/outside-people/conflicts': '/workforce',
  '/purchasing/comparison': '/purchasing',
  '/purchasing/orders': '/purchasing',
  '/ready-forms': '/procedures',
  '/stock/proposals': '/warehouses',
  '/stock/slow': '/warehouses',
  '/stock/window-needs': '/warehouses',
};

const addressesOf = (account: Account) => navigationFor(account).flatMap(({ items }) => items.map(({ href }) => href));

/** Whether the address belongs to an entry or a form that this person is not offered. The server refuses its data as well. */
export function isClosedPage(account: Account, pathname: string): boolean {
  const needed = Object.entries(OPENED_WITH).find(([address]) => matchPath(address, pathname) !== null)?.[1];
  if (needed) {
    return !isAllowedSomewhere(account, needed);
  }

  const all = (Object.keys(EVERY_RIGHT) as Permission[]).map((permission) => ({ permission, facilityIds: null }));
  const own = addressesOf(account);
  const section = Object.entries(SECTIONS).find(([address]) => matchPath(address, pathname) !== null);
  if (section && !own.includes(section[0])) {
    return isClosedPage(account, section[1]);
  }

  return addressesOf({ ...account, permissions: all }).some((href) => {
    const reading = READ_BY_LINK[href];
    return matchPath(href, pathname) !== null && !own.includes(href) && !(reading && isAllowedSomewhere(account, reading));
  });
}
