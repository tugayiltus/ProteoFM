import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { StatusSign } from './AssetSigns';
import type { AssetDetails } from './assets';

/** What the asset does now, since when, how that is known and why. The state of work on the asset is another matter. */
export function OperatingState({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { operatingStatus, operatingStatusSince: since, operatingStatusSource: source, operatingStatusReason: reason } = asset;
  const origin = [since && t('assets.statusSince', { time: dateTime(since) }), source && t(`assets.${source}`)].filter(Boolean).join(' · ');
  return (
    <VStack gap={0}>
      <StatusSign status={operatingStatus} />
      {origin && <Text type="supporting" color="secondary">{origin}</Text>}
      {reason && <Text type="supporting" color="secondary">{reason}</Text>}
    </VStack>
  );
}
