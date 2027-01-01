import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { MeterChart } from './MeterChart';
import { WorkLink } from './MeterRules';
import { CorrectDialog } from './ReadingDialogs';
import { useMeterHistory, type MeterDetails, type MeterLine } from './meters';
import { useAmounts } from './useAmounts';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
const VALUE_WIDTH = 200;

/** Every reading, correction and reset, as a chart and as a table of the same lines. */
export function MeterHistory({ meter, canManage }: { meter: MeterDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const [page, setPage] = useState(1);
  const [wrong, setWrong] = useState<MeterLine | null>(null);
  const { id, name, unit, isActive } = meter.meter;
  const { data, error } = useMeterHistory(id, page);
  const canCorrect = canManage && isActive;
  // A corrected line cannot be corrected again, so its button is gone.
  useFocusAfter(wrong !== null);
  return (
    <VStack gap={3}>
      <Heading level={2}>{t('locations.history')}</Heading>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text>{t('meters.noReading')}</Text>}
      {data && data.items.length > 0 && (
        <>
          <MeterChart name={name} unit={unit} lines={data.items} />
          <RecordTable<MeterLine & Record<string, unknown>>
            aria-label={t('meters.readings')}
            idKey="id"
            data={data.items}
            columns={[
              {
                key: 'observedAt', header: t('meters.readAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ observedAt }) => <Text>{dateTime(observedAt)}</Text>,
              },
              {
                key: 'value', header: t('meters.value'), width: proportional(1, { minWidth: VALUE_WIDTH }),
                renderCell: ({ value, kind, correctsId, correctedById }) => (
                  <HStack gap={1} wrap="wrap">
                    <Text>{amount(value, unit)}</Text>
                    {kind === 'Reset' && <Badge variant="info" label={t('meters.wasReset')} />}
                    {correctsId && <Badge variant="info" label={t('meters.correction')} />}
                    {correctedById && <Badge variant="warning" label={t('meters.corrected')} />}
                  </HStack>
                ),
              },
              {
                key: 'reason', header: t('approvals.reason'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ reason }) => <Text>{reason ?? '–'}</Text>,
              },
              {
                key: 'recordedBy', header: t('meters.recordedBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ recordedBy, recordedAt }) => (
                  <VStack gap={0}>
                    <Text>{recordedBy ?? t('workPage.formerMember')}</Text>
                    <Text type="supporting" color="secondary">{dateTime(recordedAt)}</Text>
                  </VStack>
                ),
              },
              {
                key: 'work', header: t('meters.work'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ work }) => (work ? <WorkLink work={work} /> : <Text>–</Text>),
              },
              ...(canCorrect ? [{
                key: 'correct', header: t('meters.change'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: (line: MeterLine) => (line.correctedById === null
                  ? (
                    <Button
                      label={t('meters.correctNamed', { value: amount(line.value, unit), at: dateTime(line.observedAt) })}
                      onClick={() => setWrong(line)}
                    >
                      {t('rowActions.correct')}
                    </Button>
                  )
                  : <Text>–</Text>),
              }] : []),
            ]}
          />
        </>
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('meters.readings') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
      {wrong && <CorrectDialog meter={meter} line={wrong} onClose={() => setWrong(null)} />}
    </VStack>
  );
}
