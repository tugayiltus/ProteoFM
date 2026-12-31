import { Blockquote } from '@astryxdesign/core/Blockquote';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { SuggestedStep } from './manualSuggestions';

/** Where a step comes from: the edition, the page and the words, and whether anybody compared them with the manual. */
export function StepSource({ edition, source: { page, quote, isQuoteChecked } }: {
  edition: string; source: Pick<SuggestedStep, 'page' | 'quote' | 'isQuoteChecked'>;
}) {
  const { t } = useTranslation();
  return (
    <VStack gap={1}>
      <Text>{t('manualSteps.place', { edition, page })}</Text>
      <Blockquote>{quote}</Blockquote>
      <Text type="supporting" color="secondary">{t(isQuoteChecked ? 'manualSteps.quoteChecked' : 'manualSteps.quoteUnchecked')}</Text>
    </VStack>
  );
}

/** The steps that the server found, each with its place in the manual. */
export function StepList({ steps, edition }: { steps: SuggestedStep[]; edition: string }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3} role="list" aria-label={t('manualSteps.steps')}>
      {steps.map((step) => (
        <Card key={step.id} padding={3} role="listitem">
          <VStack gap={2}>
            <Heading level={4} accessibilityLevel={3}>{step.label}</Heading>
            {step.instructions && <Text style={{ whiteSpace: 'pre-wrap' }}>{step.instructions}</Text>}
            <StepSource edition={edition} source={step} />
          </VStack>
        </Card>
      ))}
    </VStack>
  );
}
