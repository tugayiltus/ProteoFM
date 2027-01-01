import { HStack, StackItem, VStack } from '@astryxdesign/core/Stack';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import type { ReactNode } from 'react';
import { StackedGroups, TakenWidth } from './groupForm';

/** From here on the facts fit beside the content. */
const WIDE_SCREEN = '(min-width: 64rem)';
const FACTS_WIDTH = 320;
/** The menu, the space at the edges of the page and the space between the columns. */
const MENU_AND_SPACE = 312;
/** Without it a wide table pushes the facts off the screen in place of scrolling. */
const SHRINKS = { minWidth: 0 };
const KEEPS_WIDTH = { flexShrink: 0 };

/**
 * The page of one record: what happens with it on the left and its facts on the right. Nothing is set here, so the groups inside have
 * their title above their content. On a narrower screen the facts come first and what is rarely needed comes last.
 */
export function DetailColumns({ facts, rest, children }: { facts?: ReactNode; rest?: ReactNode; children: ReactNode }) {
  const isWide = useMediaQuery(WIDE_SCREEN);
  return (
    <StackedGroups value>
      {isWide
        ? (
          <HStack gap={8} vAlign="start">
            <StackItem size="fill" style={SHRINKS}><TakenWidth value={FACTS_WIDTH + MENU_AND_SPACE}><VStack gap={6}>{children}</VStack></TakenWidth></StackItem>
            <StackItem style={KEEPS_WIDTH}><VStack gap={6} width={FACTS_WIDTH}>{facts}{rest}</VStack></StackItem>
          </HStack>
        )
        : <VStack gap={6}>{facts}{children}{rest}</VStack>}
    </StackedGroups>
  );
}
