import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDebounced } from '../../shell/useDebounced';
import { useOrgId } from '../assets/assets';
import { PeopleChoice, type PeopleQuestion, type PersonItem } from '../members/PeoplePicker';
import { PEOPLE_PAGE_SIZE } from '../members/members';
import { usePeopleOfSite, useRefreshWorkforce, useSendWorkforce, type ShiftItem } from './workforce';

/** Who works in a shift. Only people who can do work in the site are offered. */
export function ShiftMembersDialog({ shift, onClose }: { shift: ShiftItem; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const [{ id, version, name, facilityId, members }] = useState(shift);
  const [chosen, setChosen] = useState<readonly PersonItem[]>(members);
  const [question, ask] = useState<PeopleQuestion>({ search: '', page: 1 });
  const { data, error } = usePeopleOfSite(facilityId, useDebounced(question.search), question.page, PEOPLE_PAGE_SIZE);
  const save = useMutation({
    mutationFn: async () => {
      const body = { version, memberIds: chosen.map((person) => person.id) };
      await send(['shift-members', orgId, id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/shifts/{id}/members', { params: { path: { orgId, id } }, headers, body }))
      ));
      onClose();
    },
  });
  const isUnsaved = chosen.length !== members.length || chosen.some((person) => !members.some((one) => one.id === person.id));
  return (
    <EditDialog
      title={t('people.members')}
      subtitle={name}
      error={save.error}
      isUnsaved={isUnsaved && !save.isPending}
      isSaving={save.isPending}
      onSave={() => save.mutate()}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={save.error} />
      <PeopleChoice
        label={t('people.members')}
        chosen={chosen}
        onChange={setChosen}
        question={question}
        onAsk={ask}
        found={data && { total: data.total, items: data.items.map((person) => ({ id: person.id, name: person.name, isActive: true })) }}
        error={error}
      />
    </EditDialog>
  );
}
