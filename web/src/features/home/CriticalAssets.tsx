import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { StatusSign } from '../assets/AssetSigns';
import { assetAddress, placeName, useAssets, type OperatingStatus } from '../assets/assets';

const CRITICAL_ADDRESS = '/assets/critical';
/** The rest stands on the page of the critical assets. */
const SHOWN = 5;

const useCritical = (status: OperatingStatus) => useAssets({
  search: '', category: null, site: null, status, criticality: null, state: null, page: 1,
}, true);

/** The critical assets that do not work. The ones that run need nobody, so they are not here. */
export function CriticalAssets() {
  const { t } = useTranslation();
  const [down, faulty] = [useCritical('Down'), useCritical('Faulty')];
  const error = down.error ?? faulty.error;
  const assets = down.data && faulty.data && [...down.data.items, ...faulty.data.items];
  return (
    <VStack gap={3}>
      <HStack gap={2} hAlign="between" vAlign="center" wrap="wrap">
        <Heading level={3} accessibilityLevel={2}>{t('assets.criticalTitle')}</Heading>
        <Link href={CRITICAL_ADDRESS}>{t('home.allCritical')}</Link>
      </HStack>
      <ProblemBanner error={error} />
      {!assets && !error && <Spinner label={t('common.loading')} />}
      {assets?.length === 0 && <Text color="secondary">{t('home.noneCritical')}</Text>}
      {assets && assets.length > 0 && (
        <List aria-label={t('assets.criticalTitle')} hasDividers>
          {assets.slice(0, SHOWN).map(({ id, name, path, operatingStatus }) => (
            <ListItem
              key={id}
              href={assetAddress(id)}
              label={name}
              description={<Text type="supporting">{placeName(path)}</Text>}
              endContent={<StatusSign status={operatingStatus} />}
            />
          ))}
        </List>
      )}
    </VStack>
  );
}
