import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { findingAddress, STATE_COLORS } from '../findings/findings';
import type { BreachItem, ObligationDetails } from './environment';

function Breach({ breach, documentName }: { breach: BreachItem; documentName: string | undefined }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const { periodFirstDay, createdAt, state, findingId } = breach;
  return (
    <VStack gap={1}>
      <HStack><Badge variant={STATE_COLORS[state]} label={t(`findings.state.${state}`)} /></HStack>
      {periodFirstDay && <Text>{`${t('environment.period')}: ${day(periodFirstDay)}`}</Text>}
      {documentName && <Text>{documentName}</Text>}
      <Text type="supporting">{dateTime(createdAt)}</Text>
      {findingId ? <Link href={findingAddress(findingId)}>{t('environment.openCase')}</Link> : <Text>{t('environment.hiddenCase')}</Text>}
    </VStack>
  );
}

/** What went wrong. Each breach has one case, and the case is worked on with the findings. */
export function Breaches({ obligation: { breaches, documents } }: { obligation: ObligationDetails }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('environment.breaches')} help={t('environment.breachesHelp')}>
      {breaches.length === 0 && <Text>{t('environment.noBreaches')}</Text>}
      {breaches.length > 0 && (
        <List aria-label={t('environment.breaches')} hasDividers>
          {breaches.map((one) => (
            <ListItem
              key={one.id}
              label={<Text>{t(`environment.breachKinds.${one.kind}`)}</Text>}
              description={<Breach breach={one} documentName={documents.find(({ id }) => id === one.documentId)?.name} />}
            />
          ))}
        </List>
      )}
    </SettingsGroup>
  );
}
