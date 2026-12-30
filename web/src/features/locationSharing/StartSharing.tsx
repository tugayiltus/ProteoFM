import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { SharingState } from './sharing';

/** The button that starts, under the rules that the person has read. Only a shift that runs now can be chosen. */
export function StartSharing({ shifts, isBusy, onStart }: { shifts: SharingState['shifts']; isBusy: boolean; onStart: (shiftId: string) => void }) {
  const { t } = useTranslation();
  const dates = useDates();
  const [chosen, setChosen] = useState<string | null>(null);
  // Two shifts at once are rare, and a shift that is over must not stay chosen.
  const shift = shifts.find(({ shiftId }) => shiftId === chosen) ?? shifts[0];
  if (!shift) {
    return <EmptyState headingLevel={2} title={t('sharing.noShift')} description={t('sharing.noShiftHelp')} />;
  }

  return (
    <VStack gap={4}>
      <Selector
        label={t('sharing.shift')}
        value={shift.shiftId}
        options={shifts.map(({ shiftId, shiftName, facilityName, endsAt }) => ({
          value: shiftId, label: t('sharing.shiftUntil', { shift: shiftName, site: facilityName, end: dates.dateTime(endsAt) }),
        }))}
        onChange={setChosen}
      />
      <Text color="secondary">{t('sharing.startHelp')}</Text>
      <HStack><Button label={t('sharing.start')} variant="primary" isLoading={isBusy} onClick={() => onStart(shift.shiftId)} /></HStack>
    </VStack>
  );
}
