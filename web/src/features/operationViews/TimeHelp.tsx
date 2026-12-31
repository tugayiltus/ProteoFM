import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';

const PARTS = ['labour', 'elapsed', 'waiting', 'plan', 'middle'] as const;

/** What tells the times of a view apart. Without it, forty minutes of labour beside twenty of elapsed time read like a mistake. */
export function TimeHelp() {
  const { t } = useTranslation();
  return (
    <VStack gap={1}>
      <Heading level={3} accessibilityLevel={2}>{t('operationViews.times.title')}</Heading>
      {PARTS.map((part) => <Text key={part}>{t(`operationViews.times.${part}`)}</Text>)}
    </VStack>
  );
}
