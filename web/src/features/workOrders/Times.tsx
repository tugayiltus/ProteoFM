import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { TimeDialog } from './TimeDialog';
import { canAddTime, minutesOf, useTimeEntries, useUnconfirmedTime, type TimeEntryItem } from './fulfilment';
import type { WorkOrderDetails } from './workOrders';

const CELL_WIDTH = 140;

/** The recorded time of the work, for the technician and for the reviewer. */
export function Times({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const [isAdding, setIsAdding] = useState(false);
  const { data, error } = useTimeEntries(workOrder.id);
  const [unconfirmed] = useUnconfirmedTime(workOrder.id);
  useFocusAfter(isAdding);
  const { timeZone } = workOrder;
  const canAdd = canAddTime(workOrder);
  return (
    <SettingsGroup title={t('fieldWork.times')} help={t('workOrders.dueHelp', { zone: timeZone })}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('fieldWork.noTimes')}</Text>}
      {data && data.length > 0 && (
        <>
          <Text>{t('fieldWork.total', { count: minutesOf(data) })}</Text>
          <Table<TimeEntryItem & Record<string, unknown>>
            aria-label={t('fieldWork.times')}
            idKey="id"
            data={data}
            columns={[
              {
                key: 'startedAt', header: t('fieldWork.startedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ startedAt }) => <Text>{dateTimeIn(timeZone, startedAt)}</Text>,
              },
              {
                key: 'endedAt', header: t('fieldWork.endedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ endedAt }) => <Text>{endedAt ? dateTimeIn(timeZone, endedAt) : t('fieldWork.running')}</Text>,
              },
              {
                key: 'minutes', header: t('fieldWork.duration'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ minutes }) => <Text>{minutes === null ? '–' : `${minutes} ${t('workOrders.minutes')}`}</Text>,
              },
              {
                key: 'kind', header: t('fieldWork.recorded'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ kind, personName, note }) => (
                  <VStack>
                    <Text>{personName ?? '–'}</Text>
                    <Text color="secondary">{t(`fieldWork.${kind}`)}</Text>
                    {note && <Text color="secondary">{note}</Text>}
                  </VStack>
                ),
              },
            ]}
          />
        </>
      )}
      {unconfirmed && !isAdding && (
        <Banner
          status="warning"
          container="card"
          title={t(canAdd ? 'fieldWork.timeUnconfirmed' : 'fieldWork.unconfirmedEnded')}
          endContent={canAdd && <Button label={t('fieldWork.sendAgain')} onClick={() => setIsAdding(true)} />}
        />
      )}
      {canAdd && !unconfirmed && <HStack><Button label={t('fieldWork.addTime')} onClick={() => setIsAdding(true)} /></HStack>}
      {isAdding && <TimeDialog workOrder={workOrder} onClose={() => setIsAdding(false)} />}
    </SettingsGroup>
  );
}
