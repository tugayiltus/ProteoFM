import { Badge } from '@astryxdesign/core/Badge';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { CONNECTION_TONES, endOf, type ConnectorItem } from './integrations';

/** Whether a connection works, with the day of its end. */
export function ConnectionState({ connection }: { connection: ConnectorItem }) {
  const { t } = useTranslation();
  const dates = useDates();
  const { status } = connection;
  return (
    <VStack gap={1}>
      <HStack><Badge variant={CONNECTION_TONES[status]} label={t(`integrations.states.${status}`)} /></HStack>
      <Text type="supporting">{t(`integrations.ends.${status}`, { time: dates.dateTime(endOf(connection)) })}</Text>
    </VStack>
  );
}
