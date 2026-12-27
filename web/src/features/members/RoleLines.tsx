import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ROLES, type Grant, type OwnRole } from './members';

interface Props { grants: readonly Grant[]; ownRoles?: readonly OwnRole[]; siteName: (id: string) => string }

/** One line for each role with the sites where it holds, first the roles of the app and then the own ones. */
export function RoleLines({ grants, ownRoles, siteName }: Props) {
  const own = ownRoles ?? [];
  const { t, i18n } = useTranslation();
  if (grants.length === 0 && own.length === 0) {
    return <Text color="secondary">{t('members.noRoles')}</Text>;
  }

  const list = new Intl.ListFormat(i18n.language, { type: 'unit' });
  const line = (name: string, places: readonly { facilityId?: string | null }[]) => {
    const sites = places.flatMap(({ facilityId }) => (facilityId ? [siteName(facilityId)] : []));
    return sites.length > 0 ? `${name}: ${list.format(sites)}` : name;
  };
  return (
    <VStack gap={0}>
      {ROLES.filter((role) => grants.some((grant) => grant.role === role)).map((role) => (
        <Text key={role}>{line(t(`members.${role}`), grants.filter((grant) => grant.role === role))}</Text>
      ))}
      {[...new Set(own.map(({ name }) => name))].map((name) => (
        <Text key={`own ${name}`}>{line(name, own.filter((role) => role.name === name))}</Text>
      ))}
    </VStack>
  );
}
