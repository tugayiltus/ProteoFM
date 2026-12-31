import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { SkuReviewItem } from './integrations';

/** A long number without a space must not make the page wider. */
const WRITTEN = { overflowWrap: 'anywhere' } as const;

/** The number of the other system, with the name that it uses. */
export function TheirNumber({ review: { outsideCode, name } }: { review: SkuReviewItem }) {
  return (
    <VStack gap={0}>
      <Text weight="semibold" style={WRITTEN}>{outsideCode}</Text>
      {name && <Text type="supporting" style={WRITTEN}>{name}</Text>}
    </VStack>
  );
}

/** The part that a person named, and what the other system takes for our number. */
export function OurNumber({ review: { partSku, partName, sku } }: { review: SkuReviewItem }) {
  const { t } = useTranslation();
  return (
    <VStack gap={0}>
      {partSku === null
        ? <Text color="secondary">{t('integrations.reviews.noPart')}</Text>
        : <Text weight="semibold" style={WRITTEN}>{partSku}</Text>}
      {partName && <Text type="supporting">{partName}</Text>}
      {sku && <Text type="supporting" style={WRITTEN}>{t('integrations.reviews.taken', { sku })}</Text>}
    </VStack>
  );
}
