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
import { RequestResult } from './RequestResult';
import { useOwnDataRequests, type OwnDataRequest } from './personalData';

const REQUEST_WIDTH = 200;
const TIME_WIDTH = 150;
const RESULT_WIDTH = 260;

type Row = OwnDataRequest & Record<string, unknown>;

/** What the person has asked for so far, and what became of it. */
export function OwnRequests() {
  const { t } = useTranslation();
  const dates = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useOwnDataRequests(page);
  return (
    <VStack gap={4}>
      <Heading level={2}>{t('personalData.history')}</Heading>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState title={t('personalData.noHistory')} />}
      {data && data.items.length > 0 && (
        <RecordTable<Row>
          aria-label={t('personalData.history')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'kind',
              header: t('personalData.request'),
              width: proportional(REQUEST_WIDTH, { minWidth: REQUEST_WIDTH }),
              renderCell: ({ kind, organizationName, details }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{t(`personalData.${kind}`)}</Text>
                  <Text color="secondary">{organizationName}</Text>
                  {details && <Text>{details}</Text>}
                </VStack>
              ),
            },
            {
              key: 'createdAt',
              header: t('personalData.askedAt'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dates.dateTime(createdAt)}</Text>,
            },
            {
              key: 'status',
              header: t('personalData.result'),
              width: proportional(RESULT_WIDTH, { minWidth: RESULT_WIDTH }),
              renderCell: (item) => <RequestResult request={item} />,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('personalData.history')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
