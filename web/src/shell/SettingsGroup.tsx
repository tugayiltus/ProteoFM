import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { ReactNode } from 'react';

/** A group of settings: what it is about on the left, the inputs on the right. */
export function SettingsGroup({ title, help, children }: { title: string; help?: string; children: ReactNode }) {
  return (
    <Grid columns={{ minWidth: 280, max: 2 }} gap={6}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2}>{title}</Heading>
        {help && <Text type="supporting" color="secondary">{help}</Text>}
      </VStack>
      <VStack gap={4}>{children}</VStack>
    </Grid>
  );
}
