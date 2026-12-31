import { Badge } from '@astryxdesign/core/Badge';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { DELIVERY_TONES, type DeliveryItem } from './integrations';

/** Whether a message arrived, and for a failed one whether it is tried again by itself. */
export function DeliveryState({ message: { state, nextTryAt } }: { message: DeliveryItem }) {
  const { t } = useTranslation();
  const dates = useDates();
  return (
    <VStack gap={1}>
      <HStack><Badge variant={DELIVERY_TONES[state]} label={t(`integrations.outbox.states.${state}`)} /></HStack>
      {state === 'Failed' && (
        <Text type="supporting">
          {nextTryAt ? t('integrations.outbox.next', { time: dates.dateTime(nextTryAt) }) : t('integrations.outbox.ended')}
        </Text>
      )}
    </VStack>
  );
}
