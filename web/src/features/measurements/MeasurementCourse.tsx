import { Heading } from '@astryxdesign/core/Heading';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { startOfDay } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { ExplainLink } from '../insights/ExplainLink';
import { ReadingChart, type ChartLimit } from '../meters/ReadingChart';
import { withDay, type Period } from '../reports/period';
import { gapDays, withLines } from './gaps';
import { useMeasurementSeries, type MeasurementDetails, type MeasurementSeries } from './measurements';

/** A chart needs a beginning and an end. */
const FEWEST_POINTS = 2;

/** Each version counts until the next one begins. The versions are the oldest first. */
const limitsOf = ({ limits, to }: MeasurementSeries): ChartLimit[] => limits.flatMap(({ id, validFrom, lower, upper }, index) => {
  const time = { from: validFrom, to: limits[index + 1]?.validFrom ?? to };
  return [
    ...(lower === null ? [] : [{ ...time, id: `${id} lower`, value: lower }]),
    ...(upper === null ? [] : [{ ...time, id: `${id} upper`, value: upper }]),
  ];
});

function Course({ details: { measurement: { name, unit }, intervalDays }, series }: { details: MeasurementDetails; series: MeasurementSeries }) {
  const { t } = useTranslation();
  const { points, limits, to, isCut } = series;
  const outside = points.filter(({ isOutside }) => isOutside).length;
  if (points.length < FEWEST_POINTS) {
    return <Text>{t('measurements.fewPoints')}</Text>;
  }

  return (
    <VStack gap={2}>
      {isCut && <Text>{t('measurements.cut')}</Text>}
      <ReadingChart
        name={name}
        unit={unit}
        points={withLines(points, intervalDays).map(({ readingId, value, observedAt, line, isOutside }) => (
          { id: readingId, value, observedAt, line, isOutside: isOutside === true }
        ))}
        limits={limitsOf(series)}
        until={to}
      />
      {limits.length > 0 && (
        <>
          <Text>{t('measurements.outsideCount', { count: outside })}</Text>
          <Text type="supporting" color="secondary">{t('measurements.chartHelp')}</Text>
        </>
      )}
      <Text type="supporting" color="secondary">{t('measurements.gapHelp', { count: gapDays(intervalDays) })}</Text>
    </VStack>
  );
}

/** The course of the values of a period, with the limits that counted then. */
export function MeasurementCourse({ details }: { details: MeasurementDetails }) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const account = useSignedIn();
  const { id, facilityId } = details.measurement;
  const [period, setPeriod] = useState<Period>({ today: false, from: null, to: null });
  const { from, to } = period;
  const { data, error } = useMeasurementSeries(
    id,
    from && startOfDay(from, timeZone),
    // The last day belongs to the choice, and the server leaves out the end.
    to && startOfDay(to, timeZone, 1),
  );
  const day = (name: 'from' | 'to', value: string | null) => ({
    value: value ?? '',
    onChange: (next: string) => setPeriod(withDay(period, name, next || null)),
    isRequired: false,
  });
  return (
    <VStack gap={3}>
      <Heading level={2}>{t('measurements.course')}</Heading>
      <HStack gap={3} wrap="wrap" vAlign="end">
        <DayInput label={t('measurements.readFrom')} input={day('from', from)} />
        <DayInput label={t('measurements.readTo')} input={day('to', to)} />
      </HStack>
      {!from && <Text type="supporting" color="secondary">{t('measurements.usualPeriod')}</Text>}
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Course details={details} series={data} />}
      <HStack><ExplainLink subject={{ meterId: id, from, to }} isAllowed={isAllowedIn(account, 'ManageWorkOrders', facilityId)} /></HStack>
    </VStack>
  );
}
