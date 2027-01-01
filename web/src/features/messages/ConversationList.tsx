import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { ListSearch } from '../../shell/ListSearch';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { conversationAddress, useConversations, type ConversationItem } from './messages';

/** The conversations of the signed-in person, the one with the latest message first. The open one is marked. */
export function ConversationList({ openId }: { openId?: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, text, change } = useAddressFilter();
  // The search and the page stay while the person goes from one conversation to the next.
  const { search: question } = useLocation();
  const search = text('search') ?? '';
  const { data, error } = useConversations(useDebounced(search), page);
  const [cleared, setCleared] = useState(0);
  const hasNoHit = search !== '' && data?.items.length === 0;
  // The button that clears the search goes away with its offer.
  useFocusAfter(hasNoHit);
  const clearSearch = () => {
    setCleared(cleared + 1);
    change('search', null);
  };
  const describe = ({ kind, lastMessageAt, isMuted }: ConversationItem) => [
    t(`messages.kind.${kind}`),
    lastMessageAt ? t('messages.latest', { when: dateTime(lastMessageAt) }) : t('messages.none'),
    ...(isMuted ? [t('messages.muted')] : []),
  ].join(' · ');
  return (
    <>
      {/* The field keeps its own text, so a search that is cleared from outside starts with a new, empty one.
          The address still has the old search at that moment. */}
      <ListSearch key={cleared} label={t('messages.search')} value={cleared > 0 ? '' : search} onChange={(value) => change('search', value)} />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && (
        <EmptyState
          headingLevel={2}
          {...(search
            ? { title: t('messages.notFound'), actions: <Button label={t('messages.clearSearch')} onClick={clearSearch} /> }
            : { title: t('messages.noConversations'), description: t('messages.noConversationsHelp') })}
        />
      )}
      {data && data.items.length > 0 && (
        <List aria-label={t('messages.title')} hasDividers>
          {data.items.map((conversation) => (
            <ListItem
              key={conversation.id}
              href={`${conversationAddress(conversation.id)}${question}`}
              label={conversation.name}
              description={<Text type="supporting">{describe(conversation)}</Text>}
              isSelected={conversation.id === openId}
              endContent={conversation.unreadCount > 0 && <Badge variant="info" label={t('messages.unread', { count: conversation.unreadCount })} />}
            />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('messages.title') })} page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />}
    </>
  );
}
