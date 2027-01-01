import { Collapsible } from '@astryxdesign/core/Collapsible';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import type { ConversationItem, ConversationPerson } from './messages';
import { usePresence } from './usePresenceSync';
import { usePresenceTexts } from './usePresenceTexts';

function Facts({ person }: { person: ConversationPerson }) {
  const { connection, duty } = usePresenceTexts()(person);
  return (
    <HStack gap={4} wrap="wrap">
      <Text type="supporting" color="secondary">{connection}</Text>
      <Text type="supporting" color="secondary">{duty}</Text>
    </HStack>
  );
}

function OtherPerson({ id, personId }: { id: string; personId: string }) {
  const { data, error } = usePresence(id, 1);
  const person = data?.items.find((one) => one.id === personId);
  return (
    <>
      <ProblemBanner error={error} />
      {person && <Facts person={person} />}
    </>
  );
}

function People({ id }: { id: string }) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const [page, setPage] = useState(1);
  const { data, error } = usePresence(id, page, isOpen);
  return (
    <Collapsible trigger={t('messages.people')} isOpen={isOpen} onOpenChange={setIsOpen}>
      <VStack gap={3}>
        <ProblemBanner error={error} />
        {isOpen && !data && !error && <Spinner label={t('common.loading')} />}
        {data && (
          <List aria-label={t('messages.people')} density="compact" hasDividers>
            {data.items.map((person) => <ListItem key={person.id} label={person.name} description={<Facts person={person} />} />)}
          </List>
        )}
        {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('messages.people') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
      </VStack>
    </Collapsible>
  );
}

/** Who is there: the other person, or the people of the department. */
export function Presence({ conversation: { id, kind, personId } }: { conversation: ConversationItem }) {
  if (kind === 'Department') {
    return <People id={id} />;
  }

  return personId ? <OtherPerson id={id} personId={personId} /> : null;
}
