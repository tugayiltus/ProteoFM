import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { use, type ReactNode, type Ref } from 'react';
import { StackedGroups } from './groupForm';

/** A group of settings: what it is about on the left, the inputs on the right. On the page of a record the title stands above. */
export function SettingsGroup({ title, help, headingRef, children }: {
  title: string; help?: string; children: ReactNode;
  /** For a group to which the focus is led. */
  headingRef?: Ref<HTMLHeadingElement>;
}) {
  const isStacked = use(StackedGroups);
  const head = (
    <VStack gap={1}>
      <Heading level={3} accessibilityLevel={2} {...(headingRef && { ref: headingRef, tabIndex: -1 })}>{title}</Heading>
      {help && <Text type="supporting" color="secondary">{help}</Text>}
    </VStack>
  );
  const body = <VStack gap={4}>{children}</VStack>;
  return isStacked
    ? <VStack gap={3}>{head}{body}</VStack>
    : <Grid columns={{ minWidth: 280, max: 2 }} gap={6}>{head}{body}</Grid>;
}
