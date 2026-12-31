import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { useTranslation } from 'react-i18next';
import { isAllowed, isAllowedIn } from '../../api/session';
import { namedOption } from '../../shell/samples';
import { useSignedIn } from '../../shell/useSignedIn';
import type { LocationItem } from '../locations/locations';
import { SITE_ROLES, type Grant, type SiteRole } from './members';
import type { RoleChoice } from './roleChoice';

interface Props {
  locations: readonly LocationItem[];
  /** The roles that the person has already. An inactive site is offered only when it is one of them. */
  given?: readonly Grant[];
  choice: RoleChoice;
  onChange: (choice: RoleChoice) => void;
}

/** One field for each role, with the sites where the signed-in person may give roles. */
export function RoleFields({ locations, given, choice, onChange }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const isGiven = (id: string) => given?.some(({ facilityId }) => facilityId === id) ?? false;
  const options = locations
    .filter(({ id, kind, isActive }) => kind === 'Facility' && (isActive || isGiven(id)) && isAllowedIn(account, 'AssignRoles', id))
    .map((item) => namedOption(t, item));
  // Only somebody who opens incidents can open them to another person. A site that was given before stays.
  const optionsOf = (role: SiteRole) => (role === 'SecurityGuard'
    ? options.filter(({ value }) => isAllowedIn(account, 'HandleIncidents', value) || choice.sites.SecurityGuard.includes(value))
    : options);
  return (
    <>
      {isAllowed(account, 'AssignRoles') && (
        <CheckboxInput
          label={t('members.OrgAdmin')}
          description={t('members.OrgAdminHelp')}
          value={choice.isAdministrator}
          onChange={(isAdministrator) => onChange({ ...choice, isAdministrator })}
        />
      )}
      {SITE_ROLES.filter((role) => optionsOf(role).length > 0 || role !== 'SecurityGuard').map((role) => (
        <MultiSelector
          key={role}
          label={t(`members.${role}`)}
          description={t(`members.${role}Help`)}
          placeholder={t('members.choose')}
          options={optionsOf(role)}
          value={[...choice.sites[role]]}
          onChange={(sites) => onChange({ ...choice, sites: { ...choice.sites, [role]: sites } })}
          triggerDisplay="labels"
        />
      ))}
    </>
  );
}
