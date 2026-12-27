import { Selector } from '@astryxdesign/core/Selector';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { EditDialog } from '../../shell/EditDialog';
import { useDebounced } from '../../shell/useDebounced';
import { PeopleChoice, type PeopleQuestion, type PersonItem } from '../members/PeoplePicker';
import { conversationAddress, useMessagingDepartments, useMessagingPeople, useOpenConversation } from './messages';

/** Opens the conversation with one person or with one of the own departments. */
export function NewConversationDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [question, ask] = useState<PeopleQuestion>({ search: '', page: 1 });
  const [people, setPeople] = useState<PersonItem[]>([]);
  const [departmentId, setDepartmentId] = useState('');
  const found = useMessagingPeople(useDebounced(question.search), question.page);
  const departments = useMessagingDepartments();
  const open = useOpenConversation();
  const personId = people[0]?.id;
  const save = () => {
    if (departmentId || personId) {
      open.mutate(departmentId ? { departmentId } : { personId: personId ?? null }, { onSuccess: ({ id }) => void navigate(conversationAddress(id)) });
    }
  };
  return (
    <EditDialog
      title={t('messages.start')}
      error={open.error ?? departments.error}
      isUnsaved={false}
      isSaving={open.isPending}
      saveLabel={t('messages.open')}
      {...((departmentId || personId) && { onSave: save })}
      onReload={() => void departments.refetch()}
      onClose={onClose}
    >
      {departments.data && departments.data.length > 0 && (
        <Selector
          label={t('messages.department')}
          description={t('messages.departmentHelp')}
          placeholder={t('messages.chooseDepartment')}
          options={departments.data.map(({ id, name }) => ({ value: id, label: name }))}
          value={departmentId}
          onChange={(value) => {
            setDepartmentId(value);
            setPeople([]);
          }}
        />
      )}
      <PeopleChoice
        label={t('messages.person')}
        emptyText={t('people.nobody')}
        isSingle
        chosen={people}
        onChange={(chosen) => {
          setPeople(chosen);
          setDepartmentId('');
        }}
        question={question}
        onAsk={ask}
        found={found.data && { total: found.data.total, items: found.data.items.map(({ id, name }) => ({ id, name, isActive: true })) }}
        error={found.error}
      />
    </EditDialog>
  );
}
