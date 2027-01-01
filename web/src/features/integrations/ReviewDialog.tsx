import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PartPicker } from '../parts/StockFields';
import type { PartEntry } from '../parts/parts';
import { RecordDialog } from './RecordDialog';
import { OurNumber, TheirNumber } from './ReviewNumbers';
import { REVIEW_TONES, useDecideReview, type ReviewDecision, type SkuReviewItem } from './integrations';

/** Below this width, in pixels, the two numbers stand under each other. */
const NUMBER_WIDTH = 200;

/**
 * One number of an outside system. The dialog keeps the number as the person saw it: a decision counts only for that state, and after a
 * change by somebody else it shows the new one and waits for a new decision.
 */
export function ReviewDialog({ opened, onClose }: { opened: SkuReviewItem; onClose: () => void }) {
  const { t } = useTranslation();
  const dates = useDates();
  const canFindParts = isAllowedSomewhere(useSignedIn(), 'ViewStock');
  const [review, setReview] = useState(opened);
  const [part, setPart] = useState<PartEntry | null>(null);
  const send = useDecideReview();
  const stateRef = useRef<HTMLElement>(null);
  const [outcome, setOutcome] = useState<'done' | 'stale' | null>(null);
  const decide = async (decision: ReviewDecision) => {
    setOutcome(null);
    const { review: now, isStale } = await send(review, decision);
    setReview(now);
    // The choice was made for another state, or it has been carried out.
    setPart(null);
    form.clear();
    setOutcome(isStale ? 'stale' : 'done');
  };
  const dismiss = useMutation({ mutationFn: () => decide(null) });
  const form = useForm({ initial: { partId: '' }, required: ['partId'], submit: ({ partId }) => {
    dismiss.reset();
    return decide({ partId });
  } });
  const isBusy = form.isPending || dismiss.isPending;
  useFocusAfter(isBusy, stateRef);
  return (
    <RecordDialog title={t('integrations.reviews.one')} subtitle={review.outsideCode} error={form.error ?? dismiss.error} isLoading={false} onClose={onClose}>
      {outcome === 'stale' && <Banner role="alert" status="warning" container="card" title={t('integrations.reviews.stale')} />}
      {outcome === 'done' && <Done text={t('integrations.inbox.changed')} />}
      <Grid columns={{ minWidth: NUMBER_WIDTH, max: 2 }} gap={4}>
        <VStack gap={1}>
          <Text type="label">{t('integrations.reviews.theirs')}</Text>
          <TheirNumber review={review} />
        </VStack>
        <VStack gap={1}>
          <Text type="label">{t('integrations.reviews.ours')}</Text>
          <OurNumber review={review} />
        </VStack>
      </Grid>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.state')}>
          <HStack ref={stateRef} tabIndex={-1}>
            <Badge variant={REVIEW_TONES[review.state]} label={t(`integrations.reviews.states.${review.state}`)} />
          </HStack>
        </MetadataListItem>
        <MetadataListItem label={t('integrations.reviews.reason')}>{t(`integrations.reviews.reasons.${review.reason}`)}</MetadataListItem>
        <MetadataListItem label={t('integrations.system')}>{review.sourceSystem}</MetadataListItem>
        <MetadataListItem label={t('integrations.reviews.vendor')}>{review.vendorName ?? t('integrations.reviews.noVendor')}</MetadataListItem>
        <MetadataListItem label={t('integrations.reviews.seen')}>{dates.dateTime(review.seenAt)}</MetadataListItem>
        {review.decidedAt && <MetadataListItem label={t('integrations.reviews.decided')}>{dates.dateTime(review.decidedAt)}</MetadataListItem>}
      </MetadataList>
      {review.state !== 'Resolved' && (
        <VStack gap={3}>
          <Text>{t('integrations.reviews.next')}</Text>
          {/* The picker stands beside the form, because Enter in its search must not send it. */}
          {canFindParts ? (
            <PartPicker
              value={part}
              onChange={(next) => {
                setPart(next);
                form.set('partId', next?.id ?? '');
              }}
              status={form.field('partId').status}
            />
          ) : <Text color="secondary">{t('integrations.reviews.noRight')}</Text>}
          <form {...form.formProps}>
            <HStack gap={2} wrap="wrap">
              {canFindParts && (
                <Button type="submit" variant="primary" label={t('integrations.reviews.map')} isLoading={form.isPending} isDisabled={dismiss.isPending} />
              )}
              {review.state !== 'Dismissed' && (
                <ConfirmButton
                  label={t('integrations.reviews.dismiss')}
                  question={t('integrations.reviews.dismissQuestion')}
                  subject={`${review.id} ${String(review.version)}`}
                  // The dialog of the number names a refusal itself: this button can be gone by then.
                  onConfirm={() => new Promise((resolve) => {
                    form.reset();
                    dismiss.mutate(undefined, { onSettled: resolve });
                  })}
                />
              )}
            </HStack>
          </form>
        </VStack>
      )}
    </RecordDialog>
  );
}
