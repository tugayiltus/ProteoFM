import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { ROLES, useMemberName } from '../members/members';
import type { Field } from './definition';

const PERSON = 'person';

/** Who answers for a step: everybody with a role, or one person. The server takes only one of the two. */
export function ResponsibleChoice({ field, onChange }: { field: Field; onChange: (field: Field) => void }) {
  const { t } = useTranslation();
  const canSeePeople = isAllowed(useSignedIn(), 'ViewMembers');
  const id = field.responsibleId ?? null;
  /** Somebody wants to name a person and has not chosen one yet. The draft cannot say that. */
  const [wantsPerson, setWantsPerson] = useState(false);
  const isPerson = id !== null || (wantsPerson && !field.responsibleRole);
  /** The person as it was chosen here. The draft holds only the id. */
  const [chosen, setChosen] = useState<PersonItem | null>(null);
  const name = useMemberName(chosen?.id === id ? null : id);
  const person = chosen?.id === id ? chosen : id && { id, name: name ?? t('procedures.contents.unknownPerson'), isActive: true };
  const put = (role: Field['responsibleRole'], next: PersonItem | null) => {
    setChosen(next);
    onChange({ ...field, responsibleRole: role ?? null, responsibleId: next?.id ?? null });
  };
  return (
    <VStack gap={3}>
      <Selector
        label={t('procedures.part.responsible')}
        value={isPerson ? PERSON : field.responsibleRole ?? null}
        placeholder={t('people.nobody')}
        options={[
          ...ROLES.map((role) => ({ value: role, label: t(`members.${role}`) })),
          ...(canSeePeople || isPerson ? [{ value: PERSON, label: t('procedures.contents.somebody') }] : []),
        ]}
        hasClear
        onChange={(value) => {
          setWantsPerson(value === PERSON);
          put(oneOf(ROLES, value), null);
        }}
      />
      {isPerson && canSeePeople && (
        <PeoplePicker
          label={t('procedures.contents.person')}
          chosen={person ? [person] : []}
          onChange={([next]) => {
            setWantsPerson(!next);
            put(null, next ?? null);
          }}
          isSingle
        />
      )}
    </VStack>
  );
}
