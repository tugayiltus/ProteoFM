import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useFocusOnVisit } from '../procedures/useFocusOnVisit';
import { StepSource } from './StepList';
import { ManualBadge } from './labels';
import { openReviews, useConfirmReview, type ProcedureSources, type Review } from './manualSources';
import { manualAddress, manualLabel, type ManualItem } from './manuals';

/** What happened to the manual since its steps were copied or confirmed. */
function Change({ manual }: { manual: ManualItem }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const { withdrawnAt, withdrawalReason, replacedById, endsOn } = manual;
  return (
    <VStack gap={1}>
      <HStack gap={2} wrap="wrap">
        <Link href={manualAddress(manual.id)}>{manualLabel(manual)}</Link>
        <ManualBadge manual={manual} />
      </HStack>
      {withdrawnAt !== null && (
        <>
          <Text>{t('manuals.withdrawnAt', { time: dateTime(withdrawnAt) })}</Text>
          <Text>{t('approvals.stepReason', { reason: withdrawalReason ?? '–' })}</Text>
        </>
      )}
      {withdrawnAt === null && endsOn !== null && <Text>{`${t('manuals.endsOn')}: ${day(endsOn)}`}</Text>}
      {replacedById !== null && <Link href={manualAddress(replacedById)}>{t('manuals.openNext')}</Link>}
    </VStack>
  );
}

interface Props {
  procedureId: string;
  sources: ProcedureSources;
  /** The version of the draft that the editor shows. */
  version: number;
  /** Why nothing can be confirmed now. */
  obstacle: string | null;
  /** Grows each time somebody is led here. */
  visit: number;
  hasField: (fieldId: string) => boolean;
  onChoose: (fieldId: string) => void;
  /** Somebody else has changed the draft or a manual. */
  onConflict: () => void;
}

/** The steps of manuals that ended. The draft cannot be published before a person has looked at them. */
function OpenReview({ sources, version, obstacle, visit, hasField, onChoose, isSending, onConfirm }: Omit<Props, 'procedureId' | 'onConflict'> & {
  isSending: boolean;
  onConfirm: (review: Review) => void;
}) {
  const { t } = useTranslation();
  const heading = useFocusOnVisit(visit);
  const reviews = openReviews(sources);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{t('manualSteps.review.title')}</Heading>
      <Text>{t('manualSteps.review.help')}</Text>
      {reviews.map(({ manual, steps }) => (
        <VStack key={manual.id} gap={3}>
          <Change manual={manual} />
          <VStack gap={3} role="list" aria-label={t('manualSteps.review.stepsOf', { manual: manualLabel(manual) })}>
            {steps.map((step) => (
              <Card key={step.fieldId} padding={3} role="listitem">
                <VStack gap={2}>
                  <Heading level={4} accessibilityLevel={3}>{step.label}</Heading>
                  <StepSource edition={manual.edition} source={step} />
                  {hasField(step.fieldId) && (
                    <HStack>
                      <Button label={t('manualSteps.review.open', { step: step.label })} onClick={() => onChoose(step.fieldId)} />
                    </HStack>
                  )}
                </VStack>
              </Card>
            ))}
          </VStack>
        </VStack>
      ))}
      {obstacle && <Text type="supporting" color="secondary">{obstacle}</Text>}
      <HStack>
        <Button
          label={t('manualSteps.review.confirm')}
          isDisabled={obstacle !== null}
          isLoading={isSending}
          onClick={() => onConfirm({ version, manuals: reviews.map(({ manual }) => ({ id: manual.id, version: manual.version })) })}
        />
      </HStack>
    </VStack>
  );
}

/** The open review, what became of it, and why it was refused. It stays on the page, so that the focus is never lost with it. */
export function ManualReview({ procedureId, onConflict, ...rest }: Props) {
  const { t } = useTranslation();
  const confirm = useConfirmReview(procedureId);
  const { needsReview } = rest.sources;
  useFocusAfter(needsReview);
  const send = (review: Review) => confirm.mutate(review, {
    onError: (error) => {
      if (isConflict(error)) {
        onConflict();
      }
    },
  });
  return (
    <>
      <ProblemBanner error={confirm.error} texts={{ 'version.conflict': t('manualSteps.review.changed') }} />
      <Unconfirmed error={confirm.error} />
      {confirm.isSuccess && !needsReview && <Done text={t('manualSteps.review.done')} />}
      {needsReview && <OpenReview {...rest} isSending={confirm.isPending} onConfirm={send} />}
    </>
  );
}
