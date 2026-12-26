import { Layout, LayoutContent, LayoutHeader } from '@astryxdesign/core/Layout';
import { HStack, StackItem, VStack } from '@astryxdesign/core/Stack';
import type { ReactNode } from 'react';
import { PageHeading } from './PageHeading';

const CONTENT_WIDTH = 1120;

/** The frame of a page inside the shell. */
export function Page({ title, language, actions, children }: {
  title: string;
  /** The language of the title when it is not the one of the interface. */
  language?: string | undefined;
  actions?: ReactNode;
  children: ReactNode;
}) {
  return (
    <Layout
      height="fill"
      contentWidth={CONTENT_WIDTH}
      header={
        <LayoutHeader hasDivider>
          <HStack vAlign="center" wrap="wrap" gap={2}>
            <StackItem size="fill"><PageHeading title={title} language={language} /></StackItem>
            {actions}
          </HStack>
        </LayoutHeader>
      }
      content={<LayoutContent padding={4}><VStack gap={6}>{children}</VStack></LayoutContent>}
    />
  );
}
