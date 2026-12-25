import { Selector } from '@astryxdesign/core/Selector';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useSignedIn } from '../../shell/useSignedIn';
import { useRefreshTeams, type TeamItem } from './teams';

/** The selector needs a text for the choice of no one. */
const NOBODY = 'nobody';

/** Chooses the leader among the members of the team. */
export function LeaderDialog({ team, onClose }: { team: TeamItem; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshTeams();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(team);
  const first = start.leaderId ?? NOBODY;
  const [leader, setLeader] = useState(first);
  const save = useMutation({
    mutationFn: () => unwrap(api.PUT('/api/v1/orgs/{orgId}/teams/{id}/leader', {
      params: { path: { orgId, id: start.id } }, body: { version: start.version, leaderId: leader === NOBODY ? null : leader },
    })),
    onSuccess: async () => {
      await refresh();
      onClose();
    },
  });
  const people = start.members.filter(({ id, isActive }) => isActive || id === start.leaderId);
  return (
    <EditDialog
      title={t('teams.leaderTitle', { name: start.name })}
      error={save.error}
      isUnsaved={leader !== first && !save.isPending && !save.isSuccess}
      isSaving={save.isPending}
      onSave={() => save.mutate()}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Selector
        label={t('teams.leader')}
        description={t('teams.leaderHelp')}
        value={leader}
        options={[{ value: NOBODY, label: t('teams.noLeader') }, ...people.map(({ id, name }) => ({ value: id, label: name }))]}
        onChange={setLeader}
      />
    </EditDialog>
  );
}
