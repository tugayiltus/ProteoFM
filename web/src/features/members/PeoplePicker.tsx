import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput, type TextInputProps } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDebounced } from '../../shell/useDebounced';
import { PEOPLE_PAGE_SIZE, usePeople } from './members';

export type PersonItem = components['schemas']['PersonItem'];

/** What a person looks for, and which part of the answer they see. */
export interface PeopleQuestion { search: string; page: number }

interface FoundPerson extends PersonItem { email?: string | null }

interface ChoiceProps {
  label: string;
  help?: string;
  chosen: readonly PersonItem[];
  onChange: (people: PersonItem[]) => void;
  /** Whether a new choice takes the place of the one before. */
  isSingle?: boolean;
  /** Says that nobody is chosen yet, where the people are no members of a group. */
  emptyText?: string;
  /** The reason why the server refused the choice. */
  status?: TextInputProps['status'];
}

interface Props extends ChoiceProps {
  /** Offers only people who may work in this site. */
  worksIn?: string;
}

/** The chosen people, and a search with pages that reaches every member. */
export function PeoplePicker({ worksIn, ...choice }: Props) {
  const [question, ask] = useState<PeopleQuestion>({ search: '', page: 1 });
  const { data, error } = usePeople(useDebounced(question.search), question.page, worksIn);
  const found = data && {
    total: data.total,
    items: data.items.map(({ id, displayName, email, isActive }) => ({ id, name: displayName, email, isActive })),
  };
  return <PeopleChoice {...choice} question={question} onAsk={ask} found={found} error={error} />;
}

/** The chosen people, and a search in a list of people that somebody else reads. */
export function PeopleChoice({ label, help, chosen, onChange, isSingle = false, emptyText, status, question: { search, page }, onAsk, found, error }: ChoiceProps & {
  question: PeopleQuestion;
  onAsk: (question: PeopleQuestion) => void;
  found: { items: FoundPerson[]; total: number } | undefined;
  error: Error | null;
}) {
  const { t } = useTranslation();
  const input = useRef<HTMLInputElement>(null);
  const remove = (id: string) => onChange(chosen.filter((person) => person.id !== id));
  return (
    <VStack gap={3}>
      <List header={<Text weight="semibold">{label}</Text>} aria-label={label} density="compact">
        {chosen.map(({ id, name, isActive }) => (
          <ListItem
            key={id}
            label={name}
            description={isActive ? undefined : <Badge label={t('people.closed')} />}
            endContent={(
              <Button
                label={t('people.remove', { name })}
                variant="ghost"
                onClick={() => {
                  remove(id);
                  // The button goes away with its row, and the focus must not get lost.
                  input.current?.focus();
                }}
              >
                {t('common.remove')}
              </Button>
            )}
          />
        ))}
      </List>
      {chosen.length === 0 && <Text color="secondary">{emptyText ?? t(isSingle ? 'people.nobody' : 'people.noMembers')}</Text>}
      {help && <Text color="secondary">{help}</Text>}
      <TextInput
        ref={input}
        type="search"
        label={t('people.search')}
        value={search}
        onChange={(text) => onAsk({ search: text, page: 1 })}
        startIcon="search"
        hasClear
        {...(status && { status })}
      />
      <ProblemBanner error={error} />
      {!found && !error && <Spinner label={t('common.loading')} />}
      {found?.items.length === 0 && <Text color="secondary">{t('people.none')}</Text>}
      {found && found.items.length > 0 && (
        <List aria-label={t('people.found')} density="compact" hasDividers>
          {found.items.map(({ id, name, email, isActive }) => {
            const isChosen = chosen.some((person) => person.id === id);
            const action = isChosen ? 'remove' : isSingle ? 'choose' : 'add';
            return (
              <ListItem
                key={id}
                label={name}
                description={email && <Text type="supporting">{email}</Text>}
                endContent={(
                  <Button
                    label={t(`people.${action}`, { name })}
                    variant="ghost"
                    onClick={() => (isChosen ? remove(id) : onChange([...(isSingle ? [] : chosen), { id, name, isActive }]))}
                  >
                    {t(isChosen ? 'common.remove' : isSingle ? 'common.choose' : 'common.add')}
                  </Button>
                )}
              />
            );
          })}
        </List>
      )}
      {found && found.total > PEOPLE_PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: label })} page={page} onChange={(next) => onAsk({ search, page: next })} totalItems={found.total} pageSize={PEOPLE_PAGE_SIZE} />
      )}
    </VStack>
  );
}
