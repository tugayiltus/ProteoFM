import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { HistoryPart } from '../measurements/HistoryPart';
import { useAmounts } from '../meters/useAmounts';
import { DaysOf } from './DaysOf';
import { SeriesChart } from './SeriesChart';
import { channelAddress, STEPS, useChannelsOf, useSeries, type Series, type SeriesPart } from './channels';
import { useSpans } from './spans';
import { useDaysOf } from './useDaysOf';
import { usePartWords } from './usePartWords';

const CELL_WIDTH = 150;

/** The total, and apart from it what no hour or day can be given. */
function Totals({ series: { meter, unit, use, useInGaps, gapSeconds, isComplete } }: { series: Series }) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const span = useSpans();
  return (
    <VStack gap={1}>
      {meter.kind === 'Counter' && <Text>{t('series.total', { amount: use === null ? t('series.noValue') : amount(use, unit) })}</Text>}
      {useInGaps > 0 && <Text>{t('series.inGaps', { amount: amount(useInGaps, unit) })}</Text>}
      {gapSeconds > 0 && <Text>{t('series.gaps', { time: span(gapSeconds) })}</Text>}
      <Text>{isComplete ? t('series.complete') : t(meter.kind === 'Counter' ? 'series.incomplete' : 'series.incompleteValues')}</Text>
    </VStack>
  );
}

/** The same values as the chart, for reading and for screen readers. */
function Parts({ series: { meter, unit, timeZone, parts } }: { series: Series }) {
  const { t } = useTranslation();
  const words = usePartWords(timeZone, unit);
  const [page, setPage] = useState(1);
  const start = (page - 1) * PAGE_SIZE;
  const amount = (key: 'use' | 'average' | 'lowest' | 'highest') => ({
    key, header: t(`series.${key}`), width: proportional(1, { minWidth: CELL_WIDTH }),
    renderCell: (part: SeriesPart) => <Text>{words.value(part[key])}</Text>,
  });
  return (
    <HistoryPart
      title={t('series.values')}
      none={t('series.noValue')}
      data={{ items: parts.slice(start, start + PAGE_SIZE), total: parts.length }}
      error={null}
      page={page}
      onPage={setPage}
    >
      <Table<SeriesPart & Record<string, unknown>>
        aria-label={t('series.values')}
        idKey="startAt"
        data={parts.slice(start, start + PAGE_SIZE)}
        columns={[
          {
            key: 'startAt', header: t('series.starts'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: (part) => <Text>{words.time(part)}</Text>,
          },
          ...(meter.kind === 'Counter' ? [amount('use')] : [amount('average'), amount('lowest'), amount('highest')]),
          {
            key: 'notes', header: t('series.notes'), width: proportional(2, { minWidth: CELL_WIDTH }),
            renderCell: (part) => <Text>{words.notes(part).join(', ')}</Text>,
          },
        ]}
      />
    </HistoryPart>
  );
}

function Shown({ series }: { series: Series }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return (
    <VStack gap={4}>
      <Text type="supporting" color="secondary">{t('series.zone', { zone: series.timeZone })}</Text>
      <Totals series={series} />
      <SeriesChart series={series} />
      {series.sources.map(({ channelId, name, startAt, endAt }) => (
        <Text key={`${channelId} ${startAt}`}>
          <Link href={channelAddress(channelId)}>{name}</Link>
          {`: ${dateTimeIn(series.timeZone, startAt)} – ${dateTimeIn(series.timeZone, endAt)}`}
        </Text>
      ))}
      <Parts key={`${series.step} ${series.parts[0]?.startAt ?? ''} ${series.parts.length}`} series={series} />
    </VStack>
  );
}

function SeriesOf({ meterId }: { meterId: string }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const days = useDaysOf(address);
  const step = oneOf(STEPS, address.text('step')) ?? 'Day';
  const { data, error } = useSeries(meterId, { from: days.from, to: days.to, step });
  return (
    <VStack gap={4}>
      <Heading level={2}>{t('series.title')}</Heading>
      <HStack gap={3} wrap="wrap">
        <DaysOf days={days} />
        <Selector
          label={t('series.step')}
          value={step}
          options={STEPS.map((value) => ({ value, label: t(`series.steps.${value}`) }))}
          onChange={(value) => address.change('step', value)}
        />
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && !error && <Shown series={data} />}
    </VStack>
  );
}

/** The values that the channels of a meter have sent. Without a channel there is nothing to show. */
export function MeterSeries({ meterId }: { meterId: string }) {
  const { data, error } = useChannelsOf(meterId);
  return (
    <>
      <ProblemBanner error={error} />
      {data && data.total > 0 && <SeriesOf meterId={meterId} />}
    </>
  );
}
