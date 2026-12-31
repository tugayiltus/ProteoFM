import { useTranslation } from 'react-i18next';

/** The names of the fields, as everywhere else in the product where one exists. */
const NAMES = {
  title: 'requests.subject', workTypeId: 'approvals.workType', categoryId: 'requests.category', priority: 'requestCategories.priority',
  summary: 'suggestions.summary', symptom: 'suggestions.symptom', steps: 'suggestions.steps', assetId: 'requests.asset',
  locationId: 'assets.location', departmentId: 'departments.department', estimateMinutes: 'workOrders.estimate', dueAt: 'workOrders.due',
} as const;
const isNamed = (name: string): name is keyof typeof NAMES => name in NAMES;

export function useFieldNames() {
  const { t } = useTranslation();
  return (name: string) => (isNamed(name) ? t(NAMES[name]) : name);
}

/** The parts of a source that a field can come from, by the names of the server. */
const ORIGINS = {
  text: 'text', transcript: 'transcript', picture: 'picture', title: 'title', description: 'description', severity: 'severity',
  categoryId: 'category', assetId: 'asset', locationId: 'place', dueAt: 'due', 'asset.departmentId': 'assetDepartment',
  'workOrder.categoryId': 'inspection', reading: 'reading', 'meter.name': 'measurement', 'meter.assetId': 'measurement',
  'meter.locationId': 'measurement', 'limit.title': 'limit', 'limit.priority': 'limit', rule: 'rule',
} as const;
const isOrigin = (name: string): name is keyof typeof ORIGINS => name in ORIGINS;

/** Says in words which part of the source a field comes from. */
export function useOrigin() {
  const { t } = useTranslation();
  return (sourceField: string) => (isOrigin(sourceField) ? t(`suggestions.origins.${ORIGINS[sourceField]}`) : null);
}
