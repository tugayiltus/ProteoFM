import type { components } from '../src/api/schema';
import { SITE } from './locations';
import { NORTH } from './people';

type ImportDetails = components['schemas']['ImportDetails'];
type ImportIssue = ImportDetails['issues']['items'][number];

export const IMPORTS = `/orgs/${NORTH.id}/imports`;
export const PREVIEW = `POST ${IMPORTS}/preview`;

const id = (last: number) => `0199b3a0-0000-7000-8000-0000000004${last}`;

/** Two new locations and one that exists already. */
export const READY: ImportDetails = {
  id: id(11),
  kind: 'Locations',
  facilityId: SITE.id,
  status: 'Ready',
  rowCount: 3,
  validCount: 2,
  invalidCount: 0,
  skippedCount: 1,
  errorCount: 0,
  createdAt: '2026-12-20T08:00:00Z',
  appliedAt: null,
  version: 1,
  issues: { items: [{ row: 3, column: 'code', code: 'location.code_taken', isSkipped: true }], total: 1 },
};

export const APPLIED: ImportDetails = { ...READY, status: 'Applied', appliedAt: '2026-12-20T08:05:00Z', version: 2, issues: { items: [], total: 0 } };

const FAULTS: ImportIssue[] = Array.from({ length: 30 }, (_, index) => ({ row: index + 1, column: 'name', code: 'required', isSkipped: false }));

/** More faults than one page can show. */
export const BLOCKED: ImportDetails = {
  ...READY, id: id(12), status: 'Blocked', rowCount: 30, validCount: 0, invalidCount: 30, skippedCount: 0, errorCount: 30, issues: { items: FAULTS.slice(0, 25), total: 30 },
};
export const BLOCKED_REST: ImportDetails = { ...BLOCKED, issues: { items: FAULTS.slice(25), total: 30 } };

const TEMPLATE_HEADERS = {
  Locations: '"code","name","type","parentCode"',
  Assets: '"code","name","locationCode","categoryCode","criticality","attribute.power"',
  People: '"email","displayName","facilityCode","role"',
};

const csv = (text: string) => new Response(`\uFEFF${text}\r\n`, { headers: { 'Content-Type': 'text/csv; charset=utf-8' } });

/** The answers that the page needs before a file is sent, and the list of errors. */
export const importAnswers = () => ({
  ...Object.fromEntries(Object.entries(TEMPLATE_HEADERS).map(([kind, headers]) => [`GET ${IMPORTS}/templates/${kind}`, () => csv(headers)])),
  // Everything of the organization is asked for again after an import, so also the preview that is still on the page.
  [`GET ${IMPORTS}/${READY.id}`]: () => APPLIED,
  [`GET ${IMPORTS}/${BLOCKED.id}/errors`]: () => csv('"row","column","error"'),
});

export const LOCATIONS_CSV = 'code,name,type\r\nB7,Pump house,Building\r\nB8,Workshop,Building\r\nB1,Laboratory,Building\r\n';
