import { ChatMessage, ChatMessageBubble } from '@astryxdesign/core/Chat';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { MessageFile } from './MessageFile';
import type { MessageItem } from './messages';

/** A text as it was typed. A long word such as an address breaks, so that a narrow screen shows all of it. */
const AS_WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

export const Written = ({ children }: { children: string }) => <Text style={AS_WRITTEN}>{children}</Text>;

/** Small text inside a bubble. The pale color of such a text is too weak on the bubble of a dark page. */
export const Small = ({ weight, children }: { weight?: 'semibold'; children: string }) => (
  <Text type="supporting" color="primary" {...(weight && { weight })}>{children}</Text>
);

/** The frame of one message: who wrote it, what it says, and what became of it. */
export function MessageFrame({ isOwn, author, metadata, children }: { isOwn: boolean; author: string; metadata: ReactNode; children: ReactNode }) {
  return (
    <ChatMessage sender={isOwn ? 'user' : 'assistant'} name={author} metadata={metadata}>
      <ChatMessageBubble><VStack gap={2}>{children}</VStack></ChatMessageBubble>
    </ChatMessage>
  );
}

export function ThreadMessage({ message: { isOwn, authorName, text, mentions, mentionsReader, files, work, createdAt } }: { message: MessageItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return (
    <MessageFrame
      isOwn={isOwn}
      author={isOwn ? t('messages.you') : authorName ?? t('messages.unknownAuthor')}
      metadata={(
        <HStack gap={2} wrap="wrap">
          <Text type="supporting" color="secondary">{dateTime(createdAt)}</Text>
          {isOwn && <Text type="supporting" color="secondary">{t('messages.sent')}</Text>}
        </HStack>
      )}
    >
      {mentionsReader && <Small weight="semibold">{t('messages.namesYou')}</Small>}
      {text && <Written>{text}</Written>}
      {mentions.length > 0 && <Small>{t('messages.named', { names: mentions.join(', ') })}</Small>}
      {files.map((file) => <MessageFile key={file.id} file={file} />)}
      {work && (work.id
        ? <Link href={`/work-orders/${work.id}`}>{`${work.number ?? ''} ${work.title ?? ''}`.trim()}</Link>
        : <Small>{t('messages.hiddenWork')}</Small>)}
    </MessageFrame>
  );
}
