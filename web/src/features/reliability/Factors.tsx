import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { channelAddress } from '../channels/channels';
import { useAmounts as useValues } from '../meters/useAmounts';
import { useAmounts } from '../reports/useAmounts';
import { SignalGap } from './SignalGap';
import type { RiskFactor } from './risks';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const CELL_WIDTH = 140;
const PERIOD_WIDTH = 220;

interface Props {
  factors: readonly RiskFactor[];
  /** What the table is about, for a person who cannot see where it stands. */
  label: string;
}

/** What a statement about an asset rests on: each observation beside its usual value. A gap stands there as a gap, never as a normal value. */
export function Factors({ factors, label }: Props) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { count, hours } = useAmounts();
  const valueOf = useValues();
  const sensors = [...new Set(factors.flatMap(({ sourceId }) => sourceId ?? []))];
  const sensorName = (id: string) => t('risks.sensorNumber', { number: sensors.indexOf(id) + 1 });
  const write = (kind: RiskFactor['kind'], value: number, unit: string | null) => {
    if (kind === 'HoursWithoutValues') {
      return hours(value);
    }

    return unit ? valueOf(value, unit) : count(value);
  };
  const rows = factors.map((factor) => ({ ...factor, id: `${factor.kind} ${factor.sourceId ?? ''}` }));
  const gaps = factors.filter(({ kind }) => kind === 'HoursWithoutValues');
  return (
    <VStack gap={4}>
      {gaps.map((gap) => <SignalGap key={gap.sourceId} gap={gap} sensor={gap.sourceId ? sensorName(gap.sourceId) : t('risks.sensor')} />)}
      <Table<(typeof rows)[number] & Record<string, unknown>>
        aria-label={label}
        data={rows}
        idKey="id"
        columns={[
          { key: 'kind', header: t('risks.observation'), width: proportional(2, { minWidth: NAME_WIDTH }), renderCell: ({ kind }) => <Text>{t(`risks.factor${kind}`)}</Text> },
          {
            key: 'value', header: t('risks.value'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ kind, value, unit }) => (
              <VStack gap={0}>
                <Text>{write(kind, value, unit)}</Text>
                {kind === 'HoursWithoutValues' && <Text type="supporting" color="secondary">{t('risks.notNormal')}</Text>}
              </VStack>
            ),
          },
          {
            key: 'usual', header: t('risks.usual'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ kind, usual, unit }) => (usual === null ? '–' : write(kind, usual, unit)),
          },
          {
            key: 'period', header: t('risks.period'), width: proportional(2, { minWidth: PERIOD_WIDTH }),
            renderCell: ({ from, until }) => t('risks.span', { from: dateTime(from), to: dateTime(until) }),
          },
          {
            key: 'source', header: t('risks.source'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ sourceId }) => (sourceId ? <Link href={channelAddress(sourceId)}>{sensorName(sourceId)}</Link> : '–'),
          },
        ]}
      />
    </VStack>
  );
}
