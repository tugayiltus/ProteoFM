import { Badge } from '@astryxdesign/core/Badge';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ReportRecords, ResultNotes, SliceCharts, SliceTable } from '../reportCatalogue/ReportResultView';
import type { ReportItem } from '../reportCatalogue/catalogue';
import { MEASURES, type ReportFigure } from '../reportCatalogue/result';
import { useFigures } from '../reportCatalogue/useFigures';
import { RingChart } from './RingChart';
import type { DashboardAnswer, DashboardCard } from './dashboards';

type Shown = Omit<DashboardCard, 'id'>;

/** The colors of the theme for each tone. The card names its tone too, so that a color never stands alone. */
const COLORS: Readonly<Record<DashboardCard['color'], string>> = {
  Neutral: 'var(--color-text-secondary)',
  Accent: 'var(--color-accent)',
  Good: 'var(--color-icon-success)',
  Warning: 'var(--color-icon-warning)',
  Critical: 'var(--color-icon-error)',
};

/** Whether a value keeps its target. A limit must not be passed, any other target must be reached. */
const keepsTarget = (value: number, target: number, isLimit: boolean) => (isLimit ? value <= target : value >= target);

function Total({ card, report, figure, before }: { card: Shown; report: ReportItem; figure: ReportFigure; before: ReportFigure | null }) {
  const { t } = useTranslation();
  const { amount, basis, measured, number } = useFigures();
  const { measure, target, isTargetLimit } = card;
  const value = MEASURES[measure](figure);
  const past = before && MEASURES[measure](before);
  const course = typeof value === 'number' && typeof past === 'number' && (value === past ? 'same' : value > past ? 'more' : 'less');
  const aim = target !== null && (measure === 'Value' ? amount(target, report.unit, figure.unit) : number(target));
  const isKept = target !== null && value !== null && keepsTarget(value, target, isTargetLimit);
  return (
    <VStack gap={1}>
      <Text type="display-3">{measured(figure, measure, report.unit)}</Text>
      <Text type="supporting" color="secondary">
        {measure === 'Value' ? basis(figure, report) : t(`reportResult.measure.${measure}`)}
      </Text>
      {before && (
        <Text type="supporting">
          {[t('dashboards.before', { value: measured(before, measure, report.unit) }), course && t(`dashboards.course.${course}`)].filter(Boolean).join(' ')}
        </Text>
      )}
      {aim && (
        <HStack gap={1} wrap="wrap" vAlign="center">
          <Text type="supporting">{t(isTargetLimit ? 'dashboards.atMost' : 'dashboards.atLeast', { value: aim })}</Text>
          {value !== null && <Badge variant={isKept ? 'success' : 'error'} label={t(isKept ? 'dashboards.kept' : 'dashboards.missed')} />}
        </HStack>
      )}
    </VStack>
  );
}

/** What a card shows in its shape. The editor draws an unsaved card with the same part. */
export function CardFigures({ card, report, answer, name }: { card: Shown; report: ReportItem; answer: DashboardAnswer; name: string }) {
  const { t } = useTranslation();
  const { amount, number, sliceName } = useFigures();
  const { shape, dimension, measure } = card;
  const { totals, slices, sliceCount, rows } = answer.result;
  // Without anything before, a sum has no figure at all, and the reader must see that too.
  const past = ({ unit }: ReportFigure): ReportFigure | null => (
    answer.before && (answer.before.find((one) => one.unit === unit) ?? { unit, value: null, numerator: 0, denominator: 0, rows: 0, hasGaps: false })
  );
  const title = dimension ? `${name}, ${t('reportResult.by', { dimension: t(`reportResult.dimension.${dimension}`) })}` : name;
  const table = dimension && slices.length > 0 && <SliceTable report={report} dimension={dimension} slices={slices} label={title} measure={measure} />;
  return (
    <VStack gap={3}>
      <ResultNotes result={answer.result} />
      {totals.length === 0 && <Text type="display-3">{t('reportResult.noData')}</Text>}
      {totals.map((one) => <Total key={one.unit ?? ''} card={card} report={report} figure={one} before={past(one)} />)}
      {dimension && sliceCount > slices.length && (
        <Text type="supporting">{t('reportResult.firstSlices', { shown: slices.length, count: sliceCount })}</Text>
      )}
      {shape === 'Table' && (table || (!dimension && rows.items.length > 0 && <ReportRecords report={report} rows={rows.items} />))}
      {shape === 'Ring' && dimension && totals.map(({ unit }) => (
        <RingChart
          key={unit ?? ''}
          name={unit ? `${title}, ${unit}` : title}
          points={slices.map((slice) => {
            const one = slice.figures.find((figure) => figure.unit === unit);
            return { key: slice.key, label: sliceName(slice, dimension), value: one ? MEASURES[measure](one) : null };
          })}
          write={(value) => (measure === 'Value' ? amount(value, report.unit, unit) : number(value))}
        />
      ))}
      {shape === 'Line' && dimension && (
        <SliceCharts report={report} dimension={dimension} slices={slices} name={title} measure={measure} shape="Line" color={COLORS[card.color]} />
      )}
      {/* Names do not fit below narrow columns, so places, people and kinds lie on their side. */}
      {shape === 'Column' && dimension && (
        <SliceCharts
          report={report} dimension={dimension} slices={slices} name={title} measure={measure} color={COLORS[card.color]}
          shape={dimension === 'Day' || dimension === 'Month' ? 'Column' : 'Bar'}
        />
      )}
      {(shape === 'Ring' || shape === 'Line' || shape === 'Column') && table && (
        <Collapsible trigger={<Text>{t('dashboards.asTable')}</Text>} defaultIsOpen={false}>{table}</Collapsible>
      )}
    </VStack>
  );
}
