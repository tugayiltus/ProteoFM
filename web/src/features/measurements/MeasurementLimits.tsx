import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { HistoryPart } from './HistoryPart';
import { LimitDialog } from './LimitDialog';
import { useMeasurementLimits, type MeasurementDetails, type MeasurementLimit } from './measurements';
import { useLimitText } from './useLimitText';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;

/** Every version of the limits. A version is never changed, so an old alarm keeps the limit that it broke. */
export function MeasurementLimits({ details, canManage }: { details: MeasurementDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const limitText = useLimitText();
  const [page, setPage] = useState(1);
  const [isOpen, setIsOpen] = useState(false);
  const { id, unit, isActive } = details.measurement;
  const { data, error } = useMeasurementLimits(id, page);
  return (
    <>
      <HistoryPart
        title={t('measurements.limits')}
        actions={canManage && isActive && <Button label={t('measurements.newLimit')} onClick={() => setIsOpen(true)} />}
        none={t('measurements.noLimits')}
        data={data}
        error={error}
        page={page}
        onPage={setPage}
      >
        <RecordTable<MeasurementLimit & Record<string, unknown>>
          aria-label={t('measurements.limits')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'validFrom', header: t('measurements.validFrom'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ validFrom }) => <Text>{dateTime(validFrom)}</Text>,
            },
            {
              key: 'operator', header: t('measurements.outsideWhen'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (limit) => <Text>{limitText(limit, unit)}</Text>,
            },
            {
              key: 'title', header: t('meters.work'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ makesWork, title, priority }) => (
                <VStack gap={0}>
                  <Text>{makesWork ? title : t('measurements.noWork')}</Text>
                  {makesWork && priority && <Text type="supporting" color="secondary">{t(`priority.${priority}`)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'createdBy', header: t('meters.recordedBy'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdBy, createdAt }) => (
                <VStack gap={0}>
                  <Text>{createdBy ?? t('workPage.formerMember')}</Text>
                  <Text type="supporting" color="secondary">{dateTime(createdAt)}</Text>
                </VStack>
              ),
            },
          ]}
        />
      </HistoryPart>
      {isOpen && <LimitDialog details={details} onClose={() => setIsOpen(false)} />}
    </>
  );
}
