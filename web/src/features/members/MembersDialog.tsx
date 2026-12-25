import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { PeoplePicker, type PersonItem } from './PeoplePicker';

interface Props {
  name: string;
  members: readonly PersonItem[];
  /** Offers only people who may work in this site. */
  worksIn?: string;
  onSave: (memberIds: string[]) => Promise<unknown>;
  onReload: () => void;
  onClose: () => void;
}

/** The members of a department or of a team, saved in one step. */
export function MembersDialog({ name, members, worksIn, onSave, onReload, onClose }: Props) {
  const { t } = useTranslation();
  // What the person saw stays the base, also when the list behind it is read again.
  const [first] = useState(members);
  const [chosen, setChosen] = useState<readonly PersonItem[]>(members);
  const save = useMutation({ mutationFn: () => onSave(chosen.map(({ id }) => id)), onSuccess: onClose });
  const isChanged = chosen.length !== first.length || chosen.some(({ id }) => !first.some((person) => person.id === id));
  return (
    <EditDialog
      title={t('people.membersOf', { name })}
      error={save.error}
      isUnsaved={isChanged && !save.isPending && !save.isSuccess}
      isSaving={save.isPending}
      onSave={() => save.mutate()}
      onReload={onReload}
      onClose={onClose}
    >
      <PeoplePicker label={t('people.members')} chosen={chosen} onChange={setChosen} worksIn={worksIn} />
    </EditDialog>
  );
}
