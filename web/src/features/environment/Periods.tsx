import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { isConflict } from '../../api/queries';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { oneOf } from '../assets/assets';
import { inspectionAddress } from '../inspections/inspections';
import { PERIOD_COLORS, PERIOD_STATES, useAmount, useObligationSteps, usePeriods, type PeriodItem } from './environment';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 170;
/** The column with the button. A button that does not fit cuts its text off. */
const RECORD_WIDTH = 230;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 222;

/** What was measured in each period. The filter and the page stand in the address. */
export function Periods({ obligationId, canRecord }: { obligationId: string; canRecord: boolean }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const amount = useAmount();
  const address = useAddressFilter();
  const state = oneOf(PERIOD_STATES, address.text('status'));
  const { data, error } = usePeriods(obligationId, state, address.page);
  const navigate = useNavigate();
  const { record, refresh } = useObligationSteps(obligationId);
  const start = useMutation({
    mutationFn: record,
    onSuccess: (inspection) => (inspection ? navigate(inspectionAddress(inspection.id)) : undefined),
  });
  const reload = async () => {
    await refresh();
    start.reset();
  };
  // The offer of the current version goes away with the error.
  useFocusAfter(isConflict(start.error));
  return (
    <VStack gap={4}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2}>{t('environment.periods')}</Heading>
        <Text type="supporting" color="secondary">{t('environment.periodsHelp')}</Text>
      </VStack>
      <ProblemBanner
        error={start.error}
        endContent={isConflict(start.error) ? <Button label={t('common.reload')} onClick={() => void reload()} /> : undefined}
      />
      <Unconfirmed error={start.error} />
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
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<PeriodItem & Record<string, unknown>>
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
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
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
              key: 'recordedAt', header: t('environment.record'), width: proportional(1, { minWidth: RECORD_WIDTH }),
              renderCell: ({ firstDay, inspectionId, recordedAt, recordedBy }) => (
                <VStack gap={0}>
                  {recordedAt && <Text type="supporting">{`${recordedBy ?? t('workPage.formerMember')}, ${dateTime(recordedAt)}`}</Text>}
                  {inspectionId && <Link href={inspectionAddress(inspectionId)}>{t('environment.openRecord', { day: day(firstDay) })}</Link>}
                  {!inspectionId && canRecord && (
                    <Button
                      label={t('environment.startRecord', { day: day(firstDay) })}
                      isDisabled={start.isPending && start.variables !== firstDay}
                      isLoading={start.isPending && start.variables === firstDay}
                      onClick={() => start.mutate(firstDay)}
                    >
                      {/* The row names the period already. The name of the button repeats it for a screen reader. */}
                      {t('environment.startRecordShort')}
                    </Button>
                  )}
                  {!inspectionId && !canRecord && '–'}
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
    </VStack>
  );
}
