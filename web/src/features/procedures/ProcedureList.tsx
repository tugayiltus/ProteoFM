import { Selector } from '@astryxdesign/core/Selector';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { ListSearch } from '../../shell/ListSearch';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { CategoryPicker } from '../assets/CategoryPicker';
import { oneOf, useCategory } from '../assets/assets';
import { typeName, useAllWorkTypes } from '../workCatalog/workCatalog';
import { SECTORS, useProcedures, type ProcedureItem, type ProcedureState } from './procedures';

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  state: ProcedureState | null;
  /** Filters that only one of the pages has. */
  filters?: ReactNode;
  none: string;
  /** What the person can do when nothing matches. */
  noneActions?: ReactNode;
  children: (items: ProcedureItem[]) => ReactNode;
}

/** The procedures of the organization with the search and the filters. The library and the forms differ only in the table. */
export function ProcedureList({ address, state, filters, none, noneActions, children }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canSeeCategories = isAllowedSomewhere(account, 'ViewAssets');
  const canSeeTypes = isAllowedSomewhere(account, 'ViewWorkOrders');
  const sector = oneOf(SECTORS, address.text('sector'));
  const subSector = address.text('subSector') ?? '';
  const category = address.id('category');
  const workType = address.id('workType');
  const { data: chosen } = useCategory(canSeeCategories ? category : null);
  const { data: workTypes } = useAllWorkTypes(canSeeTypes);
  const { data, error } = useProcedures({
    search: useDebounced(address.search), state, sector, subSector: useDebounced(subSector), category, workType, page: address.page,
  });
  return (
    <ListFrame
      address={address}
      searchLabel={t('procedures.search')}
      filters={(
        <>
          {filters}
          <Selector
            label={t('procedures.sector')}
            value={sector}
            placeholder={t('procedures.anySector')}
            options={SECTORS.map((value) => ({ value, label: t(`procedures.sectors.${value}`) }))}
            onChange={(value) => address.change('sector', value)}
            hasClear
          />
          <ListSearch label={t('procedures.subSector')} value={subSector} onChange={(text) => address.change('subSector', text)} />
          {canSeeCategories && (
            <CategoryPicker value={(category && chosen) || null} onChange={(value) => address.change('category', value?.id ?? null)} isFilter />
          )}
          {canSeeTypes && (
            <Selector
              label={t('approvals.workType')}
              value={workType}
              placeholder={t('procedures.anyWorkType')}
              options={(workTypes ?? []).map((type) => ({ value: type.id, label: typeName(t, type) }))}
              onChange={(value) => address.change('workType', value)}
              hasClear
              hasSearch
            />
          )}
        </>
      )}
      none={none}
      noneActions={noneActions}
      error={error}
      data={data}
    >
      {children(data?.items ?? [])}
    </ListFrame>
  );
}
