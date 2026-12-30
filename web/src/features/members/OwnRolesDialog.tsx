import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowed, isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useSignedIn } from '../../shell/useSignedIn';
import type { LocationItem } from '../locations/locations';
import { useRefreshRoleProfiles, useRoleProfiles, type RoleProfile } from '../workflows/workflows';
import type { MemberItem } from './members';

type MemberProfiles = components['schemas']['MemberProfiles'];
type Place = MemberProfiles['grants'][number];

const isSame = (one: Place, other: Place) => one.profileId === other.profileId && one.facilityId === other.facilityId;

interface Props { member: MemberItem; locations: readonly LocationItem[]; onClose: () => void }

/** The own roles of one person, saved in one step. They stand beside the roles of the app. */
export function OwnRolesDialog({ member, locations, onClose }: Props) {
  const { t } = useTranslation();
  const { organization: { id: orgId } } = useSignedIn();
  const profiles = useRoleProfiles();
  const given = useQuery({
    queryKey: ['orgs', orgId, 'members', member.id, 'role-profiles'],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/members/{id}/role-profiles', { params: { path: { orgId, id: member.id } }, signal })),
    // An old answer would lead to a conflict.
    gcTime: 0,
  });
  if (profiles.data && given.data) {
    return <Choice name={member.displayName} profiles={profiles.data.items} given={given.data} locations={locations} onClose={onClose} />;
  }

  return (
    <EditDialog title={t('members.ownRolesFor', { name: member.displayName })} error={null} isUnsaved={false} isSaving={false} onReload={onClose} onClose={onClose}>
      <ProblemBanner error={profiles.error ?? given.error} />
      {!profiles.error && !given.error && <Spinner label={t('common.loading')} />}
    </EditDialog>
  );
}

function Choice({ name, profiles, given, locations, onClose }: {
  name: string; profiles: readonly RoleProfile[]; given: MemberProfiles; locations: readonly LocationItem[]; onClose: () => void;
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const refresh = useRefreshRoleProfiles();
  // What the person saw stays the base. An answer that is read again meanwhile must not change the choice.
  const [start] = useState(given);
  const [grants, setGrants] = useState<readonly Place[]>(start.grants);
  const save = useMutation({
    mutationFn: () => unwrap(api.PUT('/api/v1/orgs/{orgId}/members/{id}/role-profiles', {
      params: { path: { orgId, id: start.id } }, body: { version: start.version, grants: [...grants] },
    })),
    onSuccess: async () => {
      await refresh();
      onClose();
    },
  });
  const isGiven = (id: string) => start.grants.some(({ facilityId }) => facilityId === id);
  const sites = locations
    .filter(({ id, kind, isActive }) => kind === 'Facility' && (isActive || isGiven(id)) && isAllowedIn(account, 'AssignRoles', id))
    .map((item) => namedOption(t, item));
  // A role out of use is offered only where the person has it already, so that it can be taken away.
  const offered = profiles.filter(({ id, isActive }) => isActive || start.grants.some(({ profileId }) => profileId === id));
  const isUnchanged = grants.length === start.grants.length && grants.every((one) => start.grants.some((other) => isSame(one, other)));
  const others = (profileId: string) => grants.filter((grant) => grant.profileId !== profileId);
  return (
    <EditDialog
      title={t('members.ownRolesFor', { name })}
      subtitle={t('members.ownRolesHelp')}
      error={save.error}
      isUnsaved={!isUnchanged && !save.isPending && !save.isSuccess}
      isSaving={save.isPending}
      {...(offered.length > 0 && { onSave: () => save.mutate() })}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      {offered.length === 0 && <Text color="secondary">{t('members.ownRolesNone')}</Text>}
      {offered.map(({ id: profileId, name: profile }) => {
        const own = grants.filter((grant) => grant.profileId === profileId);
        const isEverywhere = own.some(({ facilityId }) => facilityId === null);
        return (
          <VStack key={profileId} gap={2} role="group" aria-label={profile}>
            <Text weight="semibold">{profile}</Text>
            {isAllowed(account, 'AssignRoles') && (
              <CheckboxInput
                label={t('members.wholeOrganization')}
                value={isEverywhere}
                onChange={(value) => setGrants([...others(profileId), ...(value ? [{ profileId, facilityId: null }] : [])])}
              />
            )}
            {!isEverywhere && (
              <MultiSelector
                label={t('members.site')}
                placeholder={t('members.choose')}
                options={sites}
                value={own.flatMap(({ facilityId }) => facilityId ?? [])}
                onChange={(ids) => setGrants([...others(profileId), ...ids.map((facilityId) => ({ profileId, facilityId }))])}
                triggerDisplay="labels"
              />
            )}
          </VStack>
        );
      })}
    </EditDialog>
  );
}
