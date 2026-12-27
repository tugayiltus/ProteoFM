import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeopleChoice, type PeopleQuestion, type PersonItem } from '../members/PeoplePicker';
import { PEOPLE_PAGE_SIZE } from '../members/members';
import { useTakingPart, type ConversationPerson } from './messages';

/** Without the person who writes. When somebody else has the same name both stay, and the server says which one cannot be named. */
function withoutWriter(people: readonly ConversationPerson[], name: string) {
  return people.filter((person) => person.name === name).length === 1 ? people.filter((person) => person.name !== name) : people;
}

/** Chooses among the people who take part in the conversation. */
export function MentionPicker({ conversationId, chosen, onChange }: {
  conversationId: string;
  chosen: readonly PersonItem[];
  onChange: (people: PersonItem[]) => void;
}) {
  const { t, i18n } = useTranslation();
  const { user } = useSignedIn();
  const [question, ask] = useState<PeopleQuestion>({ search: '', page: 1 });
  const { data, error } = useTakingPart(conversationId);
  const wanted = question.search.trim().toLocaleLowerCase(i18n.language);
  const people = data && withoutWriter(data, user.displayName).filter((person) => person.name.toLocaleLowerCase(i18n.language).includes(wanted));
  const start = (question.page - 1) * PEOPLE_PAGE_SIZE;
  return (
    <PeopleChoice
      label={t('messages.mentions')}
      help={t('messages.mentionsHelp')}
      emptyText={t('people.nobody')}
      chosen={chosen}
      onChange={onChange}
      question={question}
      onAsk={ask}
      found={people && { items: people.slice(start, start + PEOPLE_PAGE_SIZE).map(({ id, name }) => ({ id, name, isActive: true })), total: people.length }}
      error={error}
    />
  );
}
