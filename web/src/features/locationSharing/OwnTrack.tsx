import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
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
import { PositionText } from './PositionText';
import { useOwnTrack, type SharingPoint } from './sharing';

const DIALOG_WIDTH = 640;
const TIME_WIDTH = 150;
const POSITION_WIDTH = 180;

type Row = SharingPoint & Record<string, unknown>;

/** The positions of one own session that are still kept, in the order in which the device measured them. */
export function OwnTrack({ sessionId, onClose }: { sessionId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const dates = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useOwnTrack(sessionId, page);
  return (
    <Dialog isOpen onOpenChange={onClose} width={DIALOG_WIDTH}>
      <Layout
        header={<DialogHeader title={t('sharing.track')} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              {!data && !error && <Spinner label={t('common.loading')} />}
              {data?.total === 0 && <EmptyState headingLevel={2} title={t('sharing.noTrack')} />}
              {data && data.items.length > 0 && (
                <RecordTable<Row>
                  aria-label={t('sharing.track')}
                  data={data.items}
                  idKey="measuredAt"
                  columns={[
                    {
                      key: 'measuredAt',
                      header: t('sharing.measuredAt'),
                      width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
                      renderCell: ({ measuredAt, isOld }) => (
                        <VStack gap={0}>
                          <Text>{dates.dateTime(measuredAt)}</Text>
                          {isOld && <Text weight="semibold">{t('sharing.arrivedLate')}</Text>}
                        </VStack>
                      ),
                    },
                    {
                      key: 'latitude',
                      header: t('sharing.position'),
                      width: proportional(POSITION_WIDTH, { minWidth: POSITION_WIDTH }),
                      renderCell: (point) => <PositionText point={point} />,
                    },
                    {
                      key: 'keepUntil',
                      header: t('sharing.keepUntil'),
                      width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
                      renderCell: ({ keepUntil }) => <Text>{dates.dateTime(keepUntil)}</Text>,
                    },
                  ]}
                />
              )}
              {data && data.total > PAGE_SIZE && (
                <Pagination label={t('sharing.track')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
              )}
            </VStack>
          </LayoutContent>
        )}
        footer={<LayoutFooter hasDivider><HStack hAlign="end"><Button label={t('common.close')} onClick={onClose} /></HStack></LayoutFooter>}
      />
    </Dialog>
  );
}
