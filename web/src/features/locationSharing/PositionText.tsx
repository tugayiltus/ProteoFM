import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';

/** About one metre. More digits would promise more than a device can know. */
const DIGITS = 5;

const degrees = (value: number) => value.toFixed(DIGITS);

/**
 * A position as text. There is no map and no link to one: a position never leaves the installation. What is wrong with it stands in words.
 */
export function PositionText({ point: { latitude, longitude, accuracyMeters, isInaccurate }, isOld = false }: {
  point: { latitude: number; longitude: number; accuracyMeters: number; isInaccurate: boolean }; isOld?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <VStack gap={0}>
      <Text>{degrees(latitude)}, {degrees(longitude)}</Text>
      <Text type="supporting">{t('sharing.accurateTo', { accuracy: Math.ceil(accuracyMeters) })}</Text>
      {isInaccurate && <Text weight="semibold">{t('sharing.inaccurate')}</Text>}
      {isOld && <Text weight="semibold">{t('sharing.old')}</Text>}
    </VStack>
  );
}
