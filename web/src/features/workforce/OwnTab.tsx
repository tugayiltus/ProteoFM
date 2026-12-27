import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { OwnLeave } from './OwnLeave';
import { QualificationNote } from './QualificationNote';
import { useToday } from './schedule';
import { useOwnQualifications } from './workforce';

function OwnQualifications() {
  const { t } = useTranslation();
  const today = useToday(useSignedIn().organization.timeZone);
  const { data, error } = useOwnQualifications();
  return (
    <SettingsGroup title={t('workforce.ownQualifications')} help={t('workforce.ownQualificationsHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text color="secondary">{t('workforce.noQualification')}</Text>}
      {data && data.length > 0 && (
        <List aria-label={t('workforce.ownQualifications')} hasDividers>
          {data.map((item) => <ListItem key={item.id} label={item.skillName} description={<QualificationNote item={item} today={today} />} />)}
        </List>
      )}
    </SettingsGroup>
  );
}

/** What concerns only the signed-in person. It needs no right to plan. */
export function OwnTab({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  return (
    <VStack gap={8}>
      <OwnLeave address={address} />
      <OwnQualifications />
    </VStack>
  );
}
