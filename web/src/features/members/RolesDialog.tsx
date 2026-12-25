import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useSignedIn } from '../../shell/useSignedIn';
import type { LocationItem } from '../locations/locations';
import { RoleFields } from './RoleFields';
import { useRefreshMembers, type MemberItem } from './members';
import { choiceOf, grantsOf, isSameChoice } from './roleChoice';

interface Props { member: MemberItem; locations: readonly LocationItem[]; onClose: () => void }

/** All roles of one person, saved in one step. The person who opens it sees only the sites that they manage. */
export function RolesDialog({ member, locations, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshMembers();
  // What the person saw stays the base. A list that is read again meanwhile must not change the choice.
  const [start] = useState(member);
  const [first] = useState(() => choiceOf(member.grants));
  const [choice, setChoice] = useState(first);
  const save = useMutation({
    mutationFn: () => unwrap(api.PUT('/api/v1/orgs/{orgId}/members/{id}/roles', {
      params: { path: { orgId, id: start.id } }, body: { version: start.version, grants: grantsOf(choice) },
    })),
    onSuccess: async () => {
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('members.editTitle', { name: start.displayName })}
      subtitle={t('members.editHelp')}
      error={save.error}
      isUnsaved={!isSameChoice(choice, first) && !save.isPending && !save.isSuccess}
      isSaving={save.isPending}
      onSave={() => save.mutate()}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <RoleFields locations={locations} given={start.grants} choice={choice} onChange={setChoice} />
    </EditDialog>
  );
}
