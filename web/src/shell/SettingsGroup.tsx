import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { use, type ReactNode, type Ref } from 'react';
import { StackedGroups } from './groupForm';

/** Wide enough for two fields beside each other, and not so wide that a line of text is hard to read. */
const READABLE = { maxWidth: 720 };

/**
 * A part of a page: its title, and below it the inputs or facts. The buttons of a form stand below the groups and so in line with them.
 * The columns of a record have a width of their own.
 */
export function SettingsGroup({ title, help, headingRef, children }: {
  title: string; help?: string; children: ReactNode;
  /** For a group to which the focus is led. */
  headingRef?: Ref<HTMLHeadingElement>;
}) {
  const isInColumns = use(StackedGroups);
  return (
    <VStack gap={3} width="100%" {...(!isInColumns && { style: READABLE })}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2} {...(headingRef && { ref: headingRef, tabIndex: -1 })}>{title}</Heading>
        {help && <Text type="supporting" color="secondary">{help}</Text>}
      </VStack>
      <VStack gap={4}>{children}</VStack>
    </VStack>
  );
}
