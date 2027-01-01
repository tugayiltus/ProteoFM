import { HStack, StackItem, VStack } from '@astryxdesign/core/Stack';
import type { ReactNode } from 'react';
import { useWideScreen } from '../../shell/useWideScreen';
import { ConversationList } from './ConversationList';

const LIST_WIDTH = 320;
/** A conversation opens at its end. The list stays in sight there, and a long one scrolls in itself. */
const STAYS = { flexShrink: 0, position: 'sticky', top: 0, maxHeight: '100dvh', overflowY: 'auto' } as const;
const SHRINKS = { minWidth: 0 };

/** The open conversation with the others beside it. A narrow screen shows the open one alone. */
export function BesideConversations({ openId, children }: { openId: string; children: ReactNode }) {
  const isWide = useWideScreen();
  return isWide
    ? (
      <HStack gap={8} vAlign="start">
        <StackItem style={STAYS}><VStack gap={4} width={LIST_WIDTH}><ConversationList openId={openId} /></VStack></StackItem>
        <StackItem size="fill" style={SHRINKS}><VStack gap={6}>{children}</VStack></StackItem>
      </HStack>
    )
    : children;
}
