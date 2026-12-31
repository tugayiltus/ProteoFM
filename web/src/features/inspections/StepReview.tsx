import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import type { Field } from '../procedures/definition';
import { useInspectionChanges, type InspectionDetails } from './inspections';
import { goToQuestion } from './questionId';
import { isUnseen } from './reviews';

/** Who has looked at the document and the video of a step, and when. */
export function StepReviewers({ field, inspection }: { field: Field; inspection: InspectionDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  return inspection.reviews.filter(({ fieldId }) => fieldId === field.id).map(({ reviewedByName, reviewedAt }) => (
    <Text key={`${reviewedAt} ${reviewedByName}`} type="supporting" color="secondary">
      {t('inspections.review.by', { name: reviewedByName ?? '–', time: dateTimeIn(inspection.item.timeZone, reviewedAt) })}
    </Text>
  ));
}

/** Asks the person to confirm that they looked at the document and the video of a step. It says that this proves no qualification. */
export function StepReview({ field, inspection, isChecked }: { field: Field; inspection: InspectionDetails; isChecked: boolean }) {
  const { t } = useTranslation();
  const { orgId, send } = useInspectionChanges(inspection.id);
  const body = { documentId: field.documentId ?? null, videoId: field.videoId ?? null };
  const confirm = useMutation({
    mutationFn: () => send(['review', field.id], (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/inspections/{id}/reviews/{field}', {
        params: { path: { orgId, id: inspection.id, field: field.id } }, body, headers,
      }))
    )),
    // The button goes away, so the focus returns to the question.
    onSuccess: () => goToQuestion(field.id),
  });
  const isOpen = isUnseen(field, inspection);
  return (
    <VStack gap={1}>
      {isOpen && isChecked && <Banner status="error" container="card" title={t('procedures.answerFaults.NotReviewed')} />}
      <StepReviewers field={field} inspection={inspection} />
      <Text type="supporting" color="secondary">{t('inspections.review.help')}</Text>
      <ProblemBanner error={confirm.error} />
      <Unconfirmed error={confirm.error} />
      {isOpen && (
        <HStack>
          <Button label={t('inspections.review.confirm')} isLoading={confirm.isPending} onClick={() => confirm.mutate()} />
        </HStack>
      )}
    </VStack>
  );
}
