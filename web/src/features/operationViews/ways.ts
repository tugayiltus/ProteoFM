import type { TFunction } from 'i18next';
import { questionOf, type OperationQuestion } from './filter';
import { viewAddress, type OperationViewItem } from './operationViews';

/** The filters that the dashboard, the board and the reports keep in their address: the part of the question that each one becomes, and its name. */
const CARRIED = {
  site: ['facilityId', 'members.site'],
  from: ['from', 'period.from'],
  to: ['to', 'period.to'],
  today: [null, 'period.today'],
  type: ['workTypeId', 'approvals.workType'],
  status: ['status', 'requests.status'],
  priority: ['priority', 'requestCategories.priority'],
  department: ['departmentId', 'departments.department'],
  team: ['teamId', 'approvals.team'],
  person: ['assigneeId', 'workOrders.responsible'],
  measure: [null, 'reports.measure'],
  asset: [null, 'requests.asset'],
} as const satisfies Record<string, readonly [keyof OperationQuestion | null, string]>;
type Carried = keyof typeof CARRIED;
const NAMES = Object.keys(CARRIED) as Carried[];
const SEPARATOR = ',';

type Read = (name: string) => string | null;

/** The address of a view with the filters of the page that leads to it. What the view does not take is named, so that it does not get lost in silence. */
export function wayTo(view: Pick<OperationViewItem, 'id' | 'filters' | 'canSplitByPerson'>, read: Read, origin: string) {
  const question = questionOf({ text: read, id: read }, view);
  const way = new URLSearchParams();
  const without = NAMES.filter((name) => {
    const value = read(name);
    const [field] = CARRIED[name];
    if (value && field && question[field] !== null) {
      way.set(name, value);
      return false;
    }

    return Boolean(value);
  });
  if (without.length > 0) {
    way.set('without', without.join(SEPARATOR));
  }

  way.set('back', origin);
  return `${viewAddress(view.id)}?${way}`;
}

/** The names of the filters that did not come along. */
export const leftOut = (t: TFunction, read: Read) => {
  const written = (read('without') ?? '').split(SEPARATOR);
  return NAMES.filter((name) => written.includes(name)).map((name) => t(CARRIED[name][1]));
};

/** The pages from which a view can be opened. */
const ORIGINS = {
  '/dashboard': 'dashboard.title', '/workforce': 'workforce.title', '/reports/work-orders': 'reports.title',
} as const;
const REPORT = /^\/reports\/R\d+$/;

/** The page from which somebody came, with its filter and its page. An address leads only to a page of this app that is known here. */
export function originOf(t: TFunction, read: Read) {
  const href = read('back') ?? '';
  const [path = ''] = href.split('?');
  const known = (Object.keys(ORIGINS) as (keyof typeof ORIGINS)[]).find((one) => one === path);
  const name = known ? t(ORIGINS[known]) : REPORT.test(path) && t('reportResult.report');
  return name ? { href, name } : null;
}
