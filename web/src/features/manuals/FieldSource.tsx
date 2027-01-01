import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { StepSource } from './StepList';
import type { ProcedureSources } from './manualSources';
import { manualAddress, manualLabel } from './manuals';

/** Says from which manual a step of a procedure came, and whether somebody has to look at it again. */
export function FieldSource({ sources, fieldId }: { sources: ProcedureSources | undefined; fieldId: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const step = sources?.steps.find((one) => one.fieldId === fieldId);
  const manual = sources?.manuals.find(({ id }) => id === step?.manualId);
  if (!step || !manual) {
    return null;
  }

  return (
    <VStack gap={1}>
      <Text>{t('manualSteps.fromManual')}</Text>
      <Link href={manualAddress(manual.id)}>{manualLabel(manual)}</Link>
      <StepSource edition={manual.edition} source={step} />
      {step.needsReview && <Text>{t('manualSteps.review.needed')}</Text>}
      {!step.needsReview && step.reviewedAt !== null && (
        <Text type="supporting" color="secondary">{t('manualSteps.review.at', { time: dateTime(step.reviewedAt) })}</Text>
      )}
    </VStack>
  );
}
