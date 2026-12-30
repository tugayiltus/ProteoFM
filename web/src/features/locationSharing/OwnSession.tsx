import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { OwnSharing } from './sharing';
import { useAfterEnd } from './useAfterEnd';
import type { useSharingSteps } from './useSharingSteps';

const stateOf = ({ isThisDevice, needsConsent, isPaused }: OwnSharing, isSending: boolean) => {
  if (!isThisDevice) {
    return 'elsewhere';
  }

  if (needsConsent) {
    return 'changed';
  }

  if (isPaused) {
    return 'paused';
  }

  return isSending ? 'sending' : 'idle';
};

/** The session that runs, with every way out of it. Any device can stop it. */
export function OwnSession({ session, policyNumber, isSending, steps }: {
  session: OwnSharing; policyNumber: number; isSending: boolean; steps: ReturnType<typeof useSharingSteps>;
}) {
  const { t } = useTranslation();
  const dates = useDates();
  const state = stateOf(session, isSending);
  const isBusy = steps.isGoing || steps.isHalting;
  useAfterEnd(session.endsAt, () => void steps.refresh());
  return (
    <VStack gap={4}>
      <Banner role="status" status={isSending ? 'success' : 'warning'} container="card" title={t(`sharing.state.${state}`)} />
      <MetadataList label={{ position: 'top' }}>
        <MetadataListItem label={t('sharing.shift')}>{session.shiftName}</MetadataListItem>
        <MetadataListItem label={t('members.site')}>{session.facilityName}</MetadataListItem>
        <MetadataListItem label={t('sharing.startedAt')}>{dates.dateTime(session.startedAt)}</MetadataListItem>
        <MetadataListItem label={t('sharing.endsAt')}>{dates.dateTime(session.endsAt)}</MetadataListItem>
        <MetadataListItem label={t('sharing.lastPoint')}>{session.lastPointAt ? dates.dateTime(session.lastPointAt) : t('sharing.noPoint')}</MetadataListItem>
      </MetadataList>
      <HStack gap={2} wrap="wrap">
        {state === 'changed' && <Button label={t('sharing.agree')} variant="primary" isLoading={steps.isGoing} onClick={() => steps.agree(policyNumber)} />}
        {state === 'paused' && <Button label={t('sharing.resume')} variant="primary" isLoading={steps.isGoing} onClick={steps.resume} />}
        {state === 'idle' && <Button label={t('sharing.goOn')} variant="primary" isLoading={steps.isGoing} onClick={steps.goOn} />}
        {(state === 'sending' || state === 'idle') && <Button label={t('sharing.pause')} isDisabled={isBusy} onClick={steps.pause} />}
        <Button label={t('sharing.stop')} isDisabled={isBusy} onClick={steps.stop} />
      </HStack>
    </VStack>
  );
}
