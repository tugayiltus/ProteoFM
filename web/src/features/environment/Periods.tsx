import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { inspectionAddress } from '../inspections/inspections';
import { PERIOD_COLORS, PERIOD_STATES, useAmount, usePeriods, type PeriodItem } from './environment';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 170;

/** What was measured in each period. The filter and the page stand in the address. */
export function Periods({ obligationId }: { obligationId: string }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const amount = useAmount();
  const address = useAddressFilter();
  const state = oneOf(PERIOD_STATES, address.text('status'));
  const { data, error } = usePeriods(obligationId, state, address.page);
  return (
    <VStack gap={4}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2}>{t('environment.periods')}</Heading>
        <Text type="supporting" color="secondary">{t('environment.periodsHelp')}</Text>
      </VStack>
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('requests.status')}
            value={state}
            placeholder={t('environment.anyState')}
            options={PERIOD_STATES.map((value) => ({ value, label: t(`environment.states.${value}`) }))}
            onChange={(value) => address.change('status', value)}
            hasClear
          />
        )}
        none={t('environment.noPeriods')}
        error={error}
        data={data}
      >
        <Table<PeriodItem & Record<string, unknown>>
          aria-label={t('environment.periods')}
          idKey="firstDay"
          data={[...data?.items ?? []]}
          columns={[
            {
              key: 'firstDay', header: t('environment.period'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ firstDay, lastDay, dueAt }) => (
                <VStack gap={0}>
                  <Text>{firstDay === lastDay ? day(firstDay) : `${day(firstDay)} – ${day(lastDay)}`}</Text>
                  <Text type="supporting" color="secondary">{t('environment.due', { time: dateTime(dueAt) })}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ state: result, isLate, thresholdNumber }) => (
                <VStack gap={1}>
                  <HStack gap={1} wrap="wrap">
                    <Badge variant={PERIOD_COLORS[result]} label={t(`environment.states.${result}`)} />
                    {isLate && <Badge variant="warning" label={t('environment.late')} />}
                  </HStack>
                  {thresholdNumber !== null && <Text type="supporting">{t('environment.judgedBy', { number: thresholdNumber })}</Text>}
                </VStack>
              ),
            },
            {
              key: 'value', header: t('environment.field'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ value, unit }) => (value === null ? '–' : amount(value, unit)),
            },
            {
              key: 'recordedAt', header: t('environment.record'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ firstDay, inspectionId, recordedAt, recordedBy }) => (
                <VStack gap={0}>
                  {recordedAt && <Text type="supporting">{`${recordedBy ?? t('workPage.formerMember')}, ${dateTime(recordedAt)}`}</Text>}
                  {inspectionId && <Link href={inspectionAddress(inspectionId)}>{t('environment.openRecord', { day: day(firstDay) })}</Link>}
                  {!inspectionId && '–'}
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
    </VStack>
  );
}
