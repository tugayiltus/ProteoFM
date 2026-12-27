import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { FigureCard } from '../reports/FigureCard';
import { useAmounts } from '../reports/useAmounts';
import type { AssetReliability } from './reliability';

/** The narrowest card, in pixels. */
const FIGURE_WIDTH = 180;
const FIGURES_IN_A_ROW = 3;
const NOTHING = '–';

/** What the records say about one asset. A figure without records says that it is unknown, and never that it is zero. */
export function Figures({ figures }: { figures: AssetReliability }) {
  const { t } = useTranslation();
  const { dateTimeIn, day } = useDates();
  const { count, hours, percent } = useAmounts();
  const { timeZone, observedFrom, observedTo, isRecorded, failures, hoursBetweenFailures, maintenance, commissionedOn, ageInDays } = figures;
  const none = t(isRecorded ? 'reliability.notObserved' : 'reliability.neverRecorded');
  const amount = (value: number | null, write: (known: number) => string) => (value === null ? { value: NOTHING, note: none } : { value: write(value) });
  const between = () => {
    if (hoursBetweenFailures !== null) {
      return { value: hours(hoursBetweenFailures), note: t('reliability.mtbfHelp') };
    }

    return { value: NOTHING, note: failures === 0 ? t('reliability.noFailure') : none };
  };
  return (
    <VStack gap={2}>
      <Text type="supporting" color="secondary">
        {observedFrom && observedTo
          ? t('reliability.observed', { from: dateTimeIn(timeZone, observedFrom), to: dateTimeIn(timeZone, observedTo), zone: timeZone })
          : none}
      </Text>
      <Grid columns={{ minWidth: FIGURE_WIDTH, max: FIGURES_IN_A_ROW }} gap={3}>
        <FigureCard name={t('reliability.standing')} {...amount(figures.standingHours, hours)} />
        <FigureCard name={t('reliability.unplanned')} {...amount(figures.unplannedHours, hours)} />
        <FigureCard name={t('reliability.failures')} {...amount(failures, count)} />
        <FigureCard name={t('reliability.mtbf')} {...between()} />
        <FigureCard
          name={t('reliability.maintenance')}
          value={maintenance.share === null ? NOTHING : percent(maintenance.done, maintenance.due)}
          note={maintenance.share === null
            ? t('reliability.noMaintenance')
            : t('reliability.maintenanceOf', { done: count(maintenance.done), due: count(maintenance.due) })}
        />
        <FigureCard
          name={t('reliability.age')}
          value={ageInDays === null ? NOTHING : t('reliability.days', { count: ageInDays })}
          note={commissionedOn ? t('reliability.commissioned', { day: day(commissionedOn) }) : t('reliability.noAge')}
        />
      </Grid>
    </VStack>
  );
}
