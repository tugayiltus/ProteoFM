import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useMoney } from '../purchasing/useMoney';
import { TimeDialog } from './TimeDialog';
import { canAddTime, minutesOf, useTimeEntries, useUnconfirmedTime, type TimeEntryItem } from './fulfilment';
import type { WorkOrderDetails } from './workOrders';

const CELL_WIDTH = 140;

/** The recorded time of the work, for the technician and for the reviewer. */
export function Times({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn, day } = useDates();
  const { money } = useMoney();
  const [isAdding, setIsAdding] = useState(false);
  const { data, error } = useTimeEntries(workOrder.id);
  const [unconfirmed] = useUnconfirmedTime(workOrder.id);
  useFocusAfter(isAdding);
  const { timeZone } = workOrder;
  // The server gives a cost only to who may read the rate, so without any there is no column that would hint at one.
  const hasCosts = data?.some(({ cost }) => cost !== null) ?? false;
  const canAdd = canAddTime(workOrder);
  return (
    <SettingsGroup title={t('fieldWork.times')} help={t('workOrders.dueHelp', { zone: timeZone })}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('fieldWork.noTimes')}</Text>}
      {data && data.length > 0 && (
        <>
          <Text>{t('fieldWork.total', { count: minutesOf(data) })}</Text>
          <RecordTable<TimeEntryItem & Record<string, unknown>>
            aria-label={t('fieldWork.times')}
            idKey="id"
            data={data}
            columns={[
              {
                key: 'activity', header: t('fieldWork.activity'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ activity }) => <Text>{t(`fieldWork.activities.${activity}`)}</Text>,
              },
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
                renderCell: ({ minutes }) => <Text>{minutes === null ? '–' : t('maintenance.duration', { count: minutes })}</Text>,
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
              ...(hasCosts ? [{
                key: 'cost', header: t('fieldWork.cost'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ cost }: TimeEntryItem) => (cost ? (
                  <VStack>
                    <Text>{money(cost.total, cost.currency)}</Text>
                    <Text color="secondary">
                      {t('fieldWork.costRate', { price: money(cost.hourlyRate, cost.currency), day: day(cost.rateStartsOn) })}
                    </Text>
                  </VStack>
                ) : <Text>–</Text>),
              }] : []),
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
