import { Badge } from '@astryxdesign/core/Badge';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { WorkLink } from '../meters/MeterRules';
import { useAmounts } from '../meters/useAmounts';
import { HistoryPart } from './HistoryPart';
import { useMeasurementAlarms, type MeasurementAlarm, type MeasurementItem } from './measurements';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;

/** Every alarm from its first reading outside the limits to the first one that is in order again. */
export function MeasurementAlarms({ measurement: { id, unit } }: { measurement: MeasurementItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const [page, setPage] = useState(1);
  const { data, error } = useMeasurementAlarms(id, page);
  return (
    <HistoryPart title={t('measurements.alarms')} none={t('measurements.noAlarms')} data={data} error={error} page={page} onPage={setPage}>
      <Table<MeasurementAlarm & Record<string, unknown>>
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
            key: 'work', header: t('meters.work'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ work }) => (work ? <WorkLink work={work} /> : <Text>–</Text>),
          },
        ]}
      />
    </HistoryPart>
  );
}
