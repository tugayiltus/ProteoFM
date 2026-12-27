import { Button } from '@astryxdesign/core/Button';
import { Divider } from '@astryxdesign/core/Divider';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { VStack } from '@astryxdesign/core/Stack';
import { useAnnounce } from '@astryxdesign/core/hooks';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { Composer } from './Composer';
import { OutgoingMessage } from './OutgoingMessage';
import { ThreadMessage } from './ThreadMessage';
import type { ConversationItem, MessageItem } from './messages';
import { useDraft, useOutgoing, type Outgoing } from './outgoing';
import { useMarkSeen, useOlder, type Thread } from './thread';
import { useLive } from './usePresenceSync';

/** So many new messages are read out in full. Of more only the number is said. */
const MOST_READ_OUT = 3;
/** Whoever is this near to the end, in pixels, follows the conversation. Above it nothing moves under the eyes of the reader. */
const NEAR_END = 200;

/** Reads out what others have written while the page is open. Older messages and those of the person stay silent. */
function useReadOut(items: readonly MessageItem[]) {
  const { t } = useTranslation();
  const announce = useAnnounce();
  const latest = items.at(-1)?.sequence ?? 0;
  const said = useRef(latest);
  useEffect(() => {
    const news = items.filter((item) => item.sequence > said.current && !item.isOwn);
    said.current = Math.max(said.current, latest);
    if (news.length > MOST_READ_OUT) {
      announce(t('messages.arrivedMany', { count: news.length }));
    } else if (news.length > 0) {
      announce(news.map((item) => t('messages.arrived', { name: item.authorName ?? t('messages.unknownAuthor'), text: item.text || t('messages.onlyFiles') })).join(' '));
    }
  }, [items, latest, announce, t]);
}

/** Shows the end of the conversation first, and stays there while the person has not moved up. */
function useFollowEnd(latest: number, outgoing: number) {
  const end = useRef<HTMLDivElement>(null);
  const isFirst = useRef(true);
  useEffect(() => {
    const isNear = (end.current?.getBoundingClientRect().bottom ?? 0) < window.innerHeight + NEAR_END;
    if (isFirst.current || isNear) {
      end.current?.scrollIntoView({ block: 'end' });
    }

    isFirst.current = false;
  }, [latest, outgoing]);
  return end;
}

/** What two texts are together, when a message goes back into a field that is not empty. */
const joined = (one: string, other: string) => [one, other].filter((text) => text.trim() !== '').join('\n');

/** The messages of a conversation and the field for the next one. */
export function ThreadView({ conversation, thread }: { conversation: ConversationItem; thread: Thread }) {
  const { t } = useTranslation();
  const { id, canWrite, name } = conversation;
  const position = useLive().positions[id];
  const read = Math.max(position?.read ?? 0, conversation.readSequence);
  const { items, last, hasOlder } = thread;
  const latest = items.at(-1)?.sequence ?? 0;
  // The mark stays where the person had stopped, also after these messages count as read.
  const [opened] = useState({ read, last: Math.max(last, position?.last ?? 0) });
  const firstNew = items.find((item) => item.sequence > opened.read && item.sequence <= opened.last && !item.isOwn)?.sequence;
  const older = useOlder(id);
  const seenError = useMarkSeen(id, latest, read);
  const { outgoing, send, sendAgain, drop } = useOutgoing(id);
  const [, changeDraft] = useDraft(id);
  const end = useFollowEnd(latest, outgoing.length);
  const field = useRef<HTMLTextAreaElement>(null);
  const olderButton = useRef<HTMLButtonElement>(null);
  useReadOut(items);
  useFocusAfter(older.isPending, olderButton);

  // The buttons below a message go away with its state, so the focus goes on to the field.
  const then = (action: () => void) => () => {
    action();
    field.current?.focus();
  };
  const takeBack = ({ key, text, people, files, work }: Outgoing) => {
    changeDraft((now) => ({
      text: joined(text, now.text),
      people: [...people, ...now.people.filter((person) => !people.some((one) => one.id === person.id))],
      files: [...files, ...now.files],
      work: work ?? now.work,
    }));
    drop(key);
  };
  return (
    <VStack gap={6} ref={end}>
      <ProblemBanner error={older.error ?? seenError} />
      {hasOlder && <Button ref={olderButton} label={t('messages.older')} isLoading={older.isPending} onClick={() => older.mutate()} />}
      {items.length === 0 && outgoing.length === 0 && <EmptyState headingLevel={2} title={t('messages.none')} />}
      <VStack gap={4} role="group" aria-label={t('messages.with', { name })}>
        {items.map((message) => (
          <VStack key={message.id} gap={4}>
            {message.sequence === firstNew && <Divider label={t('messages.new')} />}
            <ThreadMessage message={message} />
          </VStack>
        ))}
        {outgoing.map((message) => (
          <OutgoingMessage
            key={message.key}
            message={message}
            onSendAgain={then(() => sendAgain(message))}
            onChange={then(() => takeBack(message))}
            onRemove={then(() => drop(message.key))}
          />
        ))}
      </VStack>
      {canWrite
        ? <Composer conversationId={id} onSend={send} field={field} />
        : <EmptyState headingLevel={2} title={t('messages.cannotWrite')} description={t('messages.cannotWriteHelp')} />}
    </VStack>
  );
}
