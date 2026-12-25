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

interface Props {
  label: string;
  help?: string;
  chosen: readonly PersonItem[];
  onChange: (people: PersonItem[]) => void;
  /** Whether a new choice takes the place of the one before. */
  isSingle?: boolean;
  /** Offers only people who may work in this site. */
  worksIn?: string;
  /** The reason why the server refused the choice. */
  status?: TextInputProps['status'];
}

/** The chosen people, and a search with pages that reaches every member. */
export function PeoplePicker({ label, help, chosen, onChange, isSingle = false, worksIn, status }: Props) {
  const { t } = useTranslation();
  const input = useRef<HTMLInputElement>(null);
  const [search, setSearch] = useState('');
  const [page, setPage] = useState(1);
  const { data, error } = usePeople(useDebounced(search), page, worksIn);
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
      {chosen.length === 0 && <Text color="secondary">{t(isSingle ? 'people.nobody' : 'people.noMembers')}</Text>}
      {help && <Text color="secondary">{help}</Text>}
      <TextInput
        ref={input}
        type="search"
        label={t('people.search')}
        value={search}
        onChange={(text) => {
          setSearch(text);
          setPage(1);
        }}
        startIcon="search"
        hasClear
        {...(status && { status })}
      />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <Text color="secondary">{t('people.none')}</Text>}
      {data && data.items.length > 0 && (
        <List aria-label={t('people.found')} density="compact" hasDividers>
          {data.items.map(({ id, displayName: name, email, isActive }) => {
            const isChosen = chosen.some((person) => person.id === id);
            const action = isChosen ? 'remove' : isSingle ? 'choose' : 'add';
            return (
              <ListItem
                key={id}
                label={name}
                description={email}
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
      {data && data.total > PEOPLE_PAGE_SIZE && (
        <Pagination page={page} onChange={setPage} totalItems={data.total} pageSize={PEOPLE_PAGE_SIZE} />
      )}
    </VStack>
  );
}
