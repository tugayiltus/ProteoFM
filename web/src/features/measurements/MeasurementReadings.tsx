import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { WorkLink } from '../meters/MeterRules';
import { useAmounts } from '../meters/useAmounts';
import { HistoryPart } from './HistoryPart';
import { ReviewDialog } from './ReviewDialog';
import { useMeasurementReadings, type MeasurementItem, type MeasurementReading } from './measurements';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
/** The decision is a badge, which takes no second line. */
const DECISION_WIDTH = 185;

const isWaiting = ({ reviewReason, review }: MeasurementReading) => reviewReason !== null && review === null;

/** Why a reading had to wait, and what was decided. */
function Decision({ reading: { reviewReason, review } }: { reading: MeasurementReading }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  if (reviewReason === null) {
    return <Text>–</Text>;
  }

  return (
    <VStack gap={1}>
      <HStack>
        {!review && <Badge variant="warning" label={t('measurements.waits')} />}
        {review && <Badge {...(!review.isAccepted && { variant: 'warning' })} label={t(review.isAccepted ? 'measurements.accepted' : 'measurements.refused')} />}
      </HStack>
      <Text type="supporting">{t(`measurements.reviewReason.${reviewReason}`)}</Text>
      {review && <Text>{review.reason}</Text>}
      {review && (
        <Text type="supporting" color="secondary">
          {`${review.decidedBy ?? t('workPage.formerMember')}, ${dateTime(review.decidedAt)}`}
        </Text>
      )}
    </VStack>
  );
}

/** Every reading with its device and its work, also those that wait and those that never counted. */
export function MeasurementReadings({ measurement, canManage }: { measurement: MeasurementItem; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const amount = useAmounts();
  const [page, setPage] = useState(1);
  const [onlyWaiting, setOnlyWaiting] = useState(false);
  const [open, setOpen] = useState<{ reading: MeasurementReading; isAccepted: boolean } | null>(null);
  const { id, unit, isActive } = measurement;
  const { data, error } = useMeasurementReadings(id, page, onlyWaiting);
  const items = data?.items ?? [];
  // A decided reading has no buttons any more.
  useFocusAfter(open !== null);
  return (
    <>
      <HistoryPart
        title={t('meters.readings')}
        actions={(
          <CheckboxInput
            label={t('measurements.onlyWaiting')}
            value={onlyWaiting}
            onChange={(value) => {
              setOnlyWaiting(value);
              setPage(1);
            }}
          />
        )}
        none={t(onlyWaiting ? 'measurements.noneWaiting' : 'meters.noReading')}
        data={data}
        error={error}
        page={page}
        onPage={setPage}
      >
        <RecordTable<MeasurementReading & Record<string, unknown>>
          aria-label={t('meters.readings')}
          idKey="id"
          data={items}
          columns={[
            {
              key: 'observedAt', header: t('meters.readAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ observedAt }) => <Text>{dateTime(observedAt)}</Text>,
            },
            {
              key: 'value', header: t('meters.value'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ value }) => <Text>{amount(value, unit)}</Text>,
            },
            {
              key: 'review', header: t('measurements.decision'), width: proportional(1, { minWidth: DECISION_WIDTH }),
              renderCell: (reading) => <Decision reading={reading} />,
            },
            {
              key: 'device', header: t('measurements.device'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ device }) => <Text>{device ? sampleName(t, device) : '–'}</Text>,
            },
            {
              key: 'recordedBy', header: t('meters.recordedBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ recordedBy, recordedAt, origin }) => (
                <VStack gap={0}>
                  <Text>{recordedBy ?? t('workPage.formerMember')}</Text>
                  {origin && <Text type="supporting" color="secondary">{origin}</Text>}
                  <Text type="supporting" color="secondary">{dateTime(recordedAt)}</Text>
                </VStack>
              ),
            },
            {
              key: 'work', header: t('meters.work'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ work }) => (work ? <WorkLink work={work} /> : <Text>–</Text>),
            },
            ...(canManage && items.some(isWaiting) ? [{
              key: 'decide', header: t('meters.change'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (reading: MeasurementReading) => {
                const named = { value: amount(reading.value, unit), at: dateTime(reading.observedAt) };
                return isWaiting(reading)
                  ? (
                    <VStack gap={1}>
                      {isActive && (
                        <Button label={t('measurements.acceptNamed', named)} onClick={() => setOpen({ reading, isAccepted: true })}>{t('rowActions.accept')}</Button>
                      )}
                      <Button label={t('measurements.refuseNamed', named)} onClick={() => setOpen({ reading, isAccepted: false })}>{t('rowActions.refuse')}</Button>
                    </VStack>
                  )
                  : <Text>–</Text>;
              },
            }] : []),
          ]}
        />
      </HistoryPart>
      {open && <ReviewDialog measurement={measurement} {...open} onClose={() => setOpen(null)} />}
    </>
  );
}
