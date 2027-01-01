import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useOwnLooks, type SharingLook } from './sharing';

const NAME_WIDTH = 170;
const TIME_WIDTH = 150;
const COUNT_WIDTH = 110;

type Row = SharingLook & Record<string, unknown>;

/** Who has looked at the positions of the person, and when. */
export function OwnLooks() {
  const { t } = useTranslation();
  const dates = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useOwnLooks(page);
  return (
    <VStack gap={4}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2}>{t('sharing.looks')}</Heading>
        <Text type="supporting" color="secondary">{t('sharing.looksHelp')}</Text>
      </VStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState headingLevel={3} title={t('sharing.noLooks')} />}
      {data && data.items.length > 0 && (
        <RecordTable<Row>
          aria-label={t('sharing.looks')}
          data={data.items}
          idKey={({ sessionId, viewer }) => `${sessionId}/${viewer.id}`}
          columns={[
            {
              key: 'viewer',
              header: t('sharing.viewer'),
              width: proportional(NAME_WIDTH, { minWidth: NAME_WIDTH }),
              renderCell: ({ viewer }) => <Text weight="semibold">{viewer.name}</Text>,
            },
            {
              key: 'firstAt',
              header: t('sharing.firstAt'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ firstAt }) => <Text>{dates.dateTime(firstAt)}</Text>,
            },
            {
              key: 'lastAt',
              header: t('sharing.lastAt'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ lastAt }) => <Text>{dates.dateTime(lastAt)}</Text>,
            },
            {
              key: 'count',
              header: t('sharing.howOften'),
              width: proportional(COUNT_WIDTH, { minWidth: COUNT_WIDTH }),
              renderCell: ({ count }) => <Text>{t('sharing.times', { count })}</Text>,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('sharing.looks')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
