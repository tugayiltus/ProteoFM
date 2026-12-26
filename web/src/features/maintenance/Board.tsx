import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { sampleName } from '../../shell/samples';
import { useFirstDay } from '../../shell/usePreferences';
import { assetAddress } from '../assets/assets';
import { weekFrom, weeksOfMonth } from './days';
import { PeriodState } from './labels';
import { dayOfPeriod, periodAddress, timeAt, type Period } from './maintenance';

/** The narrowest columns, in pixels. On a phone the board scrolls inside its own frame. */
const ASSET_WIDTH = 140;
const DAY_WIDTH = 150;

interface Props { periods: Period[]; from: string }

/** One period on a board. The link opens its page, where it can be moved. */
function Entry({ period, hasAsset = false }: { period: Period; hasAsset?: boolean }) {
  const { t } = useTranslation();
  const { title, asset, dueAt, timeZone } = period;
  return (
    <VStack gap={1}>
      <Link href={periodAddress(period)}>{`${timeAt(dueAt, timeZone)} ${title}`}</Link>
      {hasAsset && <Text type="supporting" color="secondary">{sampleName(t, asset)}</Text>}
      <PeriodState period={period} />
    </VStack>
  );
}

const keyOf = ({ planId, periodOn }: Period) => `${planId} ${periodOn}`;

function useDayNames() {
  const { i18n } = useTranslation();
  const write = (options: Intl.DateTimeFormatOptions) => (day: string) => (
    new Intl.DateTimeFormat(i18n.language, { ...options, timeZone: 'UTC' }).format(new Date(day))
  );
  return { dated: write({ weekday: 'short', day: 'numeric', month: 'short' }), weekday: write({ weekday: 'long' }), short: write({ day: 'numeric', month: 'short' }) };
}

/** Seven days with a row for each asset. */
export function WeekBoard({ periods, from }: Props) {
  const { t } = useTranslation();
  const { dated } = useDayNames();
  const assets = [...new Map(periods.map(({ asset }) => [asset.id, asset])).values()].sort((one, other) => one.name.localeCompare(other.name));
  return (
    <Table<Period['asset'] & Record<string, unknown>>
      aria-label={t('maintenance.weekBoard')}
      idKey="id"
      data={assets}
      dividers="grid"
      verticalAlign="top"
      columns={[
        {
          key: 'name', header: t('requests.asset'), width: proportional(1, { minWidth: ASSET_WIDTH }),
          renderCell: (asset) => <Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link>,
        },
        ...weekFrom(from).map((day) => ({
          key: day,
          header: dated(day),
          width: proportional(1, { minWidth: DAY_WIDTH }),
          renderCell: ({ id }: Period['asset']) => (
            <VStack gap={3}>
              {periods.filter((period) => period.asset.id === id && dayOfPeriod(period) === day)
                .map((period) => <Entry key={keyOf(period)} period={period} />)}
            </VStack>
          ),
        })),
      ]}
    />
  );
}

/** The weeks of a month. Each one starts with the day that the person has chosen. */
export function MonthBoard({ periods, from }: Props) {
  const { t } = useTranslation();
  const { weekday, short } = useDayNames();
  const weeks = weeksOfMonth(from, useFirstDay()).map((days) => ({ key: days[0] ?? '', days }));
  const names = weekFrom(weeks[0]?.key ?? from).map(weekday);
  return (
    <Table<(typeof weeks)[number] & Record<string, unknown>>
      aria-label={t('maintenance.monthBoard')}
      idKey="key"
      data={weeks}
      dividers="grid"
      verticalAlign="top"
      columns={names.map((name, index) => ({
        key: `day${index}`,
        header: name,
        width: proportional(1, { minWidth: DAY_WIDTH }),
        renderCell: ({ days }: (typeof weeks)[number]) => {
          const day = days[index] ?? '';
          return (
            <VStack gap={3}>
              <Text type="supporting" color="secondary">{short(day)}</Text>
              {periods.filter((period) => dayOfPeriod(period) === day).map((period) => <Entry key={keyOf(period)} period={period} hasAsset />)}
            </VStack>
          );
        },
      }))}
    />
  );
}
