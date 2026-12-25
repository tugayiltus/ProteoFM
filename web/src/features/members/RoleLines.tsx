import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ROLES, type Grant } from './members';

/** One line for each role with the sites where it holds. */
export function RoleLines({ grants, siteName }: { grants: readonly Grant[]; siteName: (id: string) => string }) {
  const { t, i18n } = useTranslation();
  if (grants.length === 0) {
    return <Text color="secondary">{t('members.noRoles')}</Text>;
  }

  const list = new Intl.ListFormat(i18n.language, { type: 'unit' });
  return (
    <VStack gap={0}>
      {ROLES.filter((role) => grants.some((grant) => grant.role === role)).map((role) => {
        const sites = grants.flatMap((grant) => (grant.role === role && grant.facilityId !== null ? [siteName(grant.facilityId)] : []));
        const name = t(`members.${role}`);
        return <Text key={role}>{sites.length > 0 ? `${name}: ${list.format(sites)}` : name}</Text>;
      })}
    </VStack>
  );
}
