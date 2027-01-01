import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { useSuggestFrom } from '../assistance/suggestions';
import { WorkLink } from '../meters/MeterRules';
import { useAmounts } from '../meters/useAmounts';
import { HistoryPart } from './HistoryPart';
import { useMeasurementAlarms, type MeasurementAlarm, type MeasurementItem } from './measurements';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
const WORK_WIDTH = 245;

/** Every alarm from its first reading outside the limits to the first one that is in order again. */
export function MeasurementAlarms({ measurement: { id, unit, facilityId } }: { measurement: MeasurementItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const [page, setPage] = useState(1);
  const { data, error } = useMeasurementAlarms(id, page);
  const canPlan = isAllowedIn(useSignedIn(), 'ManageWorkOrders', facilityId);
  const suggestion = useSuggestFrom('Measurement');
  return (
    <HistoryPart title={t('measurements.alarms')} none={t('measurements.noAlarms')} data={data} error={error ?? suggestion.error} page={page} onPage={setPage}>
      <RecordTable<MeasurementAlarm & Record<string, unknown>>
        aria-label={t('measurements.alarms')}
        idKey="id"
        data={data?.items ?? []}
        columns={[
          {
            key: 'startedAt', header: t('measurements.startedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ startedAt }) => <Text>{dateTime(startedAt)}</Text>,
          },
          {
            key: 'value', header: t('measurements.firstValue'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ value }) => <Text>{amount(value, unit)}</Text>,
          },
          {
            key: 'endedAt', header: t('measurements.endedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ endedAt }) => (
              endedAt ? <Text>{dateTime(endedAt)}</Text> : <Badge variant="error" label={t('measurements.stillOpen')} />
            ),
          },
          {
            key: 'work', header: t('meters.work'), width: proportional(1, { minWidth: WORK_WIDTH }),
            renderCell: ({ id: alarmId, startedAt, work }) => {
              if (work) {
                return <WorkLink work={work} />;
              }

              return canPlan
                ? (
                    <Button
                      size="sm" label={t('suggestions.startFor', { time: dateTime(startedAt) })}
                      isLoading={suggestion.isPending && suggestion.variables === alarmId} onClick={() => suggestion.mutate(alarmId)}
                    >
                      {t('suggestions.start')}
                    </Button>
                  )
                : <Text>–</Text>;
            },
          },
        ]}
      />
    </HistoryPart>
  );
}
