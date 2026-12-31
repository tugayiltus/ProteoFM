import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';

const INDENT = 2;

interface Props {
  title: string;
  content: unknown;
}

/** What crossed the border, letter by letter. It is never read as HTML, and an address in it is no link. */
export function OutsideText({ title, content }: Props) {
  const { t } = useTranslation();
  return (
    <VStack gap={2}>
      <Heading level={3}>{title}</Heading>
      <Text type="supporting">{t('integrations.contentHelp')}</Text>
      <CodeBlock
        code={typeof content === 'string' ? content : JSON.stringify(content, null, INDENT)}
        language="plaintext"
        width="100%"
        isWrapped
        hasCopyButton={false}
      />
    </VStack>
  );
}
