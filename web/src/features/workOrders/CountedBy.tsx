import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useAsset } from '../assets/assets';
import { fullName, useAllDepartments } from '../departments/departments';
import { useMemberName } from '../members/members';
import { periodAddress } from '../reports/period';
import { usePeriodText } from '../reports/usePeriodText';
import { typeName, useAllRequestCategories, useAllWorkTypes } from '../workCatalog/workCatalog';
import type { WorkFilter } from './workFilter';

interface Props { address: ReturnType<typeof useAddressFilter>; filter: WorkFilter }

/** The filters that stand in no field of the page, such as those that a figure or the week brings along. Each one can be taken away. */
export function CountedBy({ address, filter: { measure, type, stage, column, source, category, department, person, asset, period } }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const days = usePeriodText()(period);
  const { data: types } = useAllWorkTypes(type !== null);
  const { data: categories } = useAllRequestCategories(category !== null);
  const { data: departments } = useAllDepartments(department !== null && isAllowedSomewhere(account, 'ViewTeams'));
  const { data: found } = useAsset(isAllowedSomewhere(account, 'ViewAssets') ? asset : null);
  const personName = useMemberName(person);
  const knownType = types?.find(({ id }) => id === type);
  const knownDepartment = departments?.find(({ id }) => id === department);
  /** A record whose name is not known here still filters, so it is named by what it is. */
  const record = (kind: string, name: string | undefined) => (name === undefined ? kind : `${kind}: ${name}`);
  const tokens = [
    measure && { name: 'measure', label: t(`workMeasure.${measure}`) },
    stage && { name: 'stage', label: t(`workStage.${stage}`) },
    column && { name: 'column', label: t(`workColumn.${column}`) },
    type && { name: 'type', label: knownType ? typeName(t, knownType) : t('approvals.workType') },
    source && { name: 'source', label: t(`workSource.${source}`) },
    category && { name: 'category', label: record(t('requests.category'), categories?.find(({ id }) => id === category)?.name) },
    department && {
      name: 'department', label: record(t('departments.department'), knownDepartment && fullName(knownDepartment.path, knownDepartment.name)),
    },
    person && { name: 'person', label: record(t('workOrders.responsible'), personName) },
    asset && { name: 'asset', label: record(t('requests.asset'), found?.name) },
  ].filter((token) => typeof token === 'object' && token !== null);
  if (tokens.length === 0 && !days) {
    return null;
  }

  return (
    <HStack gap={2} wrap="wrap" vAlign="center" role="group" aria-label={t('workOrders.countedBy')}>
      <Text type="supporting" color="secondary">{t('workOrders.countedBy')}</Text>
      {tokens.map(({ name, label }) => <Token key={name} label={label} onRemove={() => address.change(name, null)} />)}
      {days && <Token label={days} onRemove={() => address.changeAll(periodAddress({ today: false, from: null, to: null }))} />}
    </HStack>
  );
}
