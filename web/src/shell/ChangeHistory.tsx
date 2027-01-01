import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../api/schema';
import { ProblemBanner } from './ProblemBanner';
import { RecordTable } from './RecordTable';
import { PAGE_SIZE, useAddressFilter } from './useAddressFilter';
import { useDates } from './useDates';

type HistoryItem = components['schemas']['AssetHistoryItem'] | components['schemas']['LocationHistoryItem'];

const CELL_WIDTH = 160;

interface Props {
  label: string;
  data: { items: HistoryItem[]; total: number } | undefined;
  error: Error | null;
  /** The words for an action. */
  textOf: (action: string) => string;
}

/** What happened to one record, the latest first. The page of the list stands in the address. */
export function ChangeHistory({ label, data, error, textOf }: Props) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text>{t('common.noChanges')}</Text>}
      {data && data.total > 0 && (
        <RecordTable<HistoryItem & Record<string, unknown>>
          aria-label={label}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'action',
              header: t('assets.change'),
              width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ action }) => <Text>{textOf(action)}</Text>,
            },
            {
              key: 'actorName',
              header: t('members.person'),
              width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ actorName }) => <Text>{actorName ?? '–'}</Text>,
            },
            {
              key: 'occurredAt',
              header: t('assets.when'),
              width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ occurredAt }) => <Text>{dateTime(occurredAt)}</Text>,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: label })} page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
