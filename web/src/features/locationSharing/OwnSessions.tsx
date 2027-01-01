import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { OwnTrack } from './OwnTrack';
import { useOwnSessions, type SharingSessionRow } from './sharing';

const SHIFT_WIDTH = 160;
const TIME_WIDTH = 170;
const TRACK_WIDTH = 235;

type Row = SharingSessionRow & Record<string, unknown>;

/** When the person has shared, why it ended, and the way to the positions that are still kept. */
export function OwnSessions() {
  const { t } = useTranslation();
  const dates = useDates();
  const [page, setPage] = useState(1);
  const [opened, setOpened] = useState<string | null>(null);
  const { data, error } = useOwnSessions(page);
  return (
    <VStack gap={4}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2}>{t('sharing.sessions')}</Heading>
        <Text type="supporting" color="secondary">{t('sharing.sessionsHelp')}</Text>
      </VStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState headingLevel={3} title={t('sharing.noSessions')} />}
      {data && data.items.length > 0 && (
        <RecordTable<Row>
          aria-label={t('sharing.sessions')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'shiftName',
              header: t('sharing.shift'),
              width: proportional(SHIFT_WIDTH, { minWidth: SHIFT_WIDTH }),
              renderCell: ({ shiftName, facilityName }) => (
                <VStack gap={0}><Text weight="semibold">{shiftName}</Text><Text color="secondary">{facilityName}</Text></VStack>
              ),
            },
            {
              key: 'startedAt',
              header: t('sharing.startedAt'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ startedAt }) => <Text>{dates.dateTime(startedAt)}</Text>,
            },
            {
              key: 'endedAt',
              header: t('sharing.endedAt'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ endedAt, endReason }) => (
                <VStack gap={0}>
                  <Text>{endedAt ? dates.dateTime(endedAt) : t('sharing.running')}</Text>
                  {endReason && <Text color="secondary">{t(`sharing.endReason.${endReason}`)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'pointCount',
              header: t('sharing.track'),
              width: proportional(TRACK_WIDTH, { minWidth: TRACK_WIDTH }),
              renderCell: ({ id, pointCount, startedAt }) => (
                <VStack gap={1}>
                  <Text>{t('sharing.positions', { count: pointCount })}</Text>
                  {pointCount > 0 && (
                    <HStack>
                      <Button
                        size="sm"
                        label={t('sharing.showTrackOf', { time: dates.dateTime(startedAt) })}
                        onClick={() => setOpened(id)}
                      >
                        {t('sharing.showTrack')}
                      </Button>
                    </HStack>
                  )}
                </VStack>
              ),
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('sharing.sessions')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
      {opened !== null && <OwnTrack sessionId={opened} onClose={() => setOpened(null)} />}
    </VStack>
  );
}
