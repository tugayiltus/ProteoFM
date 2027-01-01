import { Banner } from '@astryxdesign/core/Banner';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { FigureTable } from '../../shell/FigureTable';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { FigureCard } from '../reports/FigureCard';
import { SliceChart, type ChartShape } from './SliceChart';
import type { ReportItem } from './catalogue';
import {
  MEASURES, recordAddress, type ReportDimension, type ReportFigure, type ReportMeasure, type ReportResult, type ReportRow, type ReportSlice,
} from './result';
import { useFigures } from './useFigures';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 180;
const TEXT_WIDTH = 130;
const NUMBER_WIDTH = 110;
/** So many units get a drawing of their own. The table always holds all of them. */
const MOST_CHARTS = 4;

/** What the reader has to know before trusting a figure. */
export function ResultNotes({ result }: { result: ReportResult }) {
  const { t } = useTranslation();
  const hasGaps = result.totals.some((figure) => figure.hasGaps);
  return (
    <>
      {result.isPartial && <Banner status="info" title={t('reportResult.partial')} />}
      {hasGaps && <Banner status="info" title={t('reportResult.gaps')} />}
    </>
  );
}

function Totals({ report, totals }: { report: ReportItem; totals: readonly ReportFigure[] }) {
  const { t } = useTranslation();
  const { figure, basis } = useFigures();
  return totals.length === 0
    ? <FigureCard name={t('reports.total')} value={t('reportResult.noData')} />
    : (
      <Grid columns={{ minWidth: 200, max: 4 }} gap={3}>
        {totals.map((one) => <FigureCard key={one.unit ?? ''} name={t('reports.total')} value={figure(one, report.unit)} note={basis(one, report)} />)}
      </Grid>
    );
}

/** The same numbers as the drawing, and what they were made of. */
export function SliceTable({ report, dimension, slices, label, measure = 'Value' }: {
  report: ReportItem; dimension: ReportDimension; slices: readonly ReportSlice[]; label: string; measure?: ReportMeasure;
}) {
  const { t } = useTranslation();
  const { figures, basis, sliceName } = useFigures();
  return (
    <FigureTable<ReportSlice & Record<string, unknown>>
      aria-label={label}
      idKey="key"
      data={slices.map((slice) => ({ ...slice }))}
      columns={[
        {
          key: 'name', header: t(`reportResult.dimension.${dimension}`), width: proportional(2, { minWidth: TEXT_WIDTH }),
          renderCell: (slice) => <Text>{sliceName(slice, dimension)}</Text>,
        },
        {
          key: 'value', header: t(`reportResult.measure.${measure}`), width: proportional(1, { minWidth: NUMBER_WIDTH }),
          renderCell: (slice) => <Text>{figures(slice.figures, report.unit, measure)}</Text>,
        },
        {
          key: 'basis', header: t('reportResult.basisHeader'), width: proportional(2, { minWidth: TEXT_WIDTH }),
          renderCell: (slice) => <Text type="supporting" color="secondary">{slice.figures.map((one) => basis(one, report)).join(', ')}</Text>,
        },
      ]}
    />
  );
}

const SHAPES: Readonly<Record<ReportDimension, ChartShape>> = { Day: 'Line', Month: 'Column', Site: 'Bar', Team: 'Bar', Asset: 'Bar', Kind: 'Bar' };

/** One drawing for each unit, because different units never share an axis. */
export function SliceCharts({ report, dimension, slices, name, measure = 'Value', shape = SHAPES[dimension], color }: {
  report: ReportItem; dimension: ReportDimension; slices: readonly ReportSlice[]; name: string;
  measure?: ReportMeasure; shape?: ChartShape; color?: string;
}) {
  const { number, amount, sliceName } = useFigures();
  const units = [...new Set(slices.flatMap(({ figures }) => figures.map(({ unit }) => unit)))].slice(0, MOST_CHARTS);
  return units.map((unit) => (
    <SliceChart
      key={unit ?? ''}
      name={unit ? `${name}, ${unit}` : name}
      shape={shape}
      points={slices.map((slice) => {
        const one = slice.figures.find((figure) => figure.unit === unit);
        return { key: slice.key, label: sliceName(slice, dimension), value: one ? MEASURES[measure](one) : null };
      })}
      write={(value) => (measure === 'Value' || value === null ? amount(value, report.unit, unit) : number(value))}
      {...(color && { color })}
    />
  ));
}

function Slices({ report, dimension, result }: { report: ReportItem; dimension: ReportDimension; result: ReportResult }) {
  const { t } = useTranslation();
  const { slices, sliceCount } = result;
  const title = t('reportResult.by', { dimension: t(`reportResult.dimension.${dimension}`) });
  return (
    <VStack gap={4}>
      <Heading level={3} accessibilityLevel={2}>{title}</Heading>
      {sliceCount > slices.length && <Text>{t('reportResult.firstSlices', { shown: slices.length, count: sliceCount })}</Text>}
      <SliceCharts report={report} dimension={dimension} slices={slices} name={title} />
      {slices.length === 0 ? <Text>{t('reportResult.noData')}</Text> : <SliceTable report={report} dimension={dimension} slices={slices} label={title} />}
    </VStack>
  );
}

/** The figures of a report and how they are spread. */
export function ReportResultView({ report, dimension, result }: { report: ReportItem; dimension: ReportDimension | null; result: ReportResult }) {
  return (
    <VStack gap={6}>
      <ResultNotes result={result} />
      <Totals report={report} totals={result.totals} />
      {dimension && <Slices report={report} dimension={dimension} result={result} />}
    </VStack>
  );
}

/** The records behind the figures, each with a link to its page where it has one. */
export function ReportRecords({ report, rows }: { report: ReportItem; rows: readonly ReportRow[] }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { amount } = useFigures();
  const text = (key: 'facilityName' | 'teamName' | 'assetName' | 'kind', header: string) => ({
    key, header, width: proportional(1, { minWidth: TEXT_WIDTH }), renderCell: (row: ReportRow) => <Text>{row[key]}</Text>,
  });
  return (
    <RecordTable<ReportRow & Record<string, unknown>>
      aria-label={t('reportResult.records')}
      idKey="key"
      // One record can stand in a report more than once, such as a part with two movements.
      data={rows.map((row, position) => ({ ...row, key: `${row.id}-${position}` }))}
      columns={[
        {
          key: 'name', header: t('reportResult.record'), width: proportional(2, { minWidth: NAME_WIDTH }),
          renderCell: ({ id, name }) => {
            const href = recordAddress(report.subject, id);
            return href ? <Link href={href}>{name}</Link> : <Text>{name}</Text>;
          },
        },
        {
          key: 'value', header: t('reportResult.value'), width: proportional(1, { minWidth: NUMBER_WIDTH }),
          renderCell: ({ value, unit, isPartial }) => (
            <VStack gap={0}>
              <Text>{amount(value ?? null, report.unit, unit)}</Text>
              {isPartial && <Text type="supporting" color="secondary">{t('reportResult.withoutLabour')}</Text>}
            </VStack>
          ),
        },
        { key: 'on', header: t('reportResult.dimension.Day'), width: proportional(1, { minWidth: NUMBER_WIDTH }), renderCell: ({ on }) => <Text>{on && day(on)}</Text> },
        text('facilityName', t('reportResult.dimension.Site')),
        ...(report.hasTeam ? [text('teamName', t('reportResult.dimension.Team'))] : []),
        ...(report.hasAsset && report.subject !== 'Asset' ? [text('assetName', t('reportResult.dimension.Asset'))] : []),
        text('kind', t('reportResult.dimension.Kind')),
      ]}
    />
  );
}
