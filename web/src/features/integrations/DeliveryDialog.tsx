import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { DeliveryState } from './DeliveryState';
import { OutsideText } from './OutsideText';
import { RecordDialog } from './RecordDialog';
import { useDelivery, useSendAgain, type DeliveryItem } from './integrations';

/** The two reasons that the server names itself. Everything else came from the way to the other system. */
const NO_ADDRESS = 'NoAddress';
const NO_CONNECTION = 'ConnectorEnded';

function reasonOf(t: TFunction, { error, answerStatus }: DeliveryItem) {
  if (error === NO_ADDRESS) {
    return t('integrations.outbox.noAddress');
  }

  if (error === NO_CONNECTION) {
    return t('integrations.outbox.noConnection');
  }

  return answerStatus === null ? t('integrations.outbox.noAnswer') : t('integrations.outbox.refused', { status: answerStatus });
}

/** One message with what it told and what the other system answered. */
export function DeliveryDialog({ id, onClose }: { id: string; onClose: () => void }) {
  const { t } = useTranslation();
  const dates = useDates();
  const { data, error } = useDelivery(id);
  const send = useSendAgain(id);
  const item = data?.item;
  const again = useMutation({ mutationFn: send });
  const stateRef = useRef<HTMLElement>(null);
  // Sending again takes its own button away.
  useFocusAfter(item?.state === 'Failed', stateRef);
  return (
    <RecordDialog
      title={t('integrations.outbox.message')}
      subtitle={item && t(`integrations.events.${item.eventType}`)}
      error={error}
      isLoading={!data && !error}
      onClose={onClose}
    >
      {data && item && (
        <>
          <ProblemBanner error={again.error} />
          {again.isSuccess && <Done text={t('integrations.outbox.queued')} />}
          {item.state === 'Failed' && (
            <HStack><Button label={t('integrations.outbox.again')} isLoading={again.isPending} onClick={() => again.mutate(item.version)} /></HStack>
          )}
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('locations.state')}><VStack ref={stateRef} tabIndex={-1}><DeliveryState message={item} /></VStack></MetadataListItem>
            {item.state === 'Failed' && <MetadataListItem label={t('integrations.inbox.error')}>{reasonOf(t, item)}</MetadataListItem>}
            <MetadataListItem label={t('integrations.system')}>{item.sourceSystem}</MetadataListItem>
            <MetadataListItem label={t('integrations.outbox.created')}>{dates.dateTime(item.createdAt)}</MetadataListItem>
            {item.sentAt && <MetadataListItem label={t('integrations.outbox.sent')}>{dates.dateTime(item.sentAt)}</MetadataListItem>}
            <MetadataListItem label={t('integrations.attempts')}>{String(item.attempts)}</MetadataListItem>
            {item.answerStatus !== null && <MetadataListItem label={t('integrations.outbox.answerStatus')}>{String(item.answerStatus)}</MetadataListItem>}
          </MetadataList>
          <OutsideText title={t('integrations.content')} content={data.payload} />
          {data.answer && <OutsideText title={t('integrations.outbox.answer')} content={data.answer} />}
        </>
      )}
    </RecordDialog>
  );
}
