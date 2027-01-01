import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate } from 'react-router';
import { ListFilters } from './ListFilters';
import { ProblemBanner } from './ProblemBanner';
import { PAGE_SIZE, type StateFilter, type useAddressFilter } from './useAddressFilter';

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  /** Without it the list cannot be searched by words. */
  searchLabel?: string;
  /** Without it the list has no filter for active and inactive records. */
  state?: { label: string; any: string; names: Record<NonNullable<StateFilter>, string> };
  /** Further filters, shown before the state. */
  filters?: ReactNode;
  /** Filters that a person needs less often, shown below the others. */
  moreFilters?: ReactNode;
  /** The text when nothing matches. */
  none: string;
  /** The text speaks of a search or of filters. Without any of them the list says that it is still empty. */
  isNoneForFilters?: boolean;
  /** What the person can do when nothing matches. */
  noneActions?: ReactNode;
  error: Error | null;
  data: { items: readonly unknown[]; total: number } | undefined;
  /** The table. It is shown only when there are rows. */
  children: ReactNode;
}

/** A list with search, filters and pages that stand in the address. */
export function ListFrame({ address, searchLabel, state, filters, moreFilters, none, isNoneForFilters, noneActions, error, data, children }: Props) {
  const { t } = useTranslation();
  // A page without rows although something matches lies behind the last one.
  const isBeyond = data !== undefined && data.items.length === 0 && data.total > 0;
  const lastPage = Math.ceil((data?.total ?? 0) / PAGE_SIZE);
  const isNarrowed = address.filterCount > 0 || address.search !== '';
  return (
    <VStack gap={6}>
      <ProblemBanner error={error} />
      <ListFilters address={address} searchLabel={searchLabel} more={moreFilters}>
        {(filters || state) && (
          <>
            {filters}
            {state && (
              <Selector
                label={state.label}
                value={address.state}
                placeholder={state.any}
                options={[{ value: 'active', label: state.names.active }, { value: 'inactive', label: state.names.inactive }]}
                onChange={(value) => address.change('state', value)}
                hasClear
              />
            )}
          </>
        )}
      </ListFilters>
      {isBeyond && address.page > lastPage && <Navigate to={address.linkWith({ page: String(lastPage) })} replace />}
      {(!data || isBeyond) && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState title={isNoneForFilters && !isNarrowed ? t('common.nothingYet') : none} actions={noneActions} headingLevel={2} />}
      {data && data.items.length > 0 && children}
      {data && data.total > PAGE_SIZE && (
        <Pagination page={address.page} onChange={(page) => address.change('page', String(page))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
