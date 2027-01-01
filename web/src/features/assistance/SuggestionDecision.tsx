import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useLocationTree } from '../locations/locations';
import { workOrderAddress } from '../workOrders/workOrders';
import { ApproveDialog } from './ApproveDialog';
import { RejectDialog } from './RejectDialog';
import { useSuggestionPreview, type SuggestionItem } from './suggestions';
import { useFieldNames } from './useFieldNames';

/** What a person has to do before the approval. The server refuses it for the same reasons. */
function useObstacle({ draft, source, needsChoice, missing }: SuggestionItem) {
  const { t } = useTranslation();
  const names = useFieldNames();
  if (!source.isCurrent) {
    return t('suggestions.sourceChangedHelp');
  }

  if (draft === 'Waiting') {
    return t('suggestions.waitFirst');
  }

  if (missing.length > 0) {
    return t('suggestions.missing', { fields: missing.map(names).join(', ') });
  }

  return needsChoice ? t('suggestions.choiceNeeded') : null;
}

/** The question to the person: work, or no work. */
export function SuggestionQuestion({ item }: { item: SuggestionItem }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<'approve' | 'reject' | null>(null);
  const tree = useLocationTree();
  const preview = useSuggestionPreview(item);
  const obstacle = useObstacle(item);
  const timeZone = tree.data?.find(({ id }) => id === item.facilityId)?.timeZone;
  return (
    <SettingsGroup title={t('suggestions.decide')} help={t('suggestions.decideHelp')}>
      <VStack gap={3}>
        <ProblemBanner error={tree.error} />
        {obstacle && <Text>{obstacle}</Text>}
        <HStack gap={2} wrap="wrap">
          <Button
            variant="primary" label={t('suggestions.approve')} isDisabled={obstacle !== null || !timeZone} isLoading={tree.isPending || preview.isPending}
            onClick={() => setOpen('approve')}
          />
          <Button label={t('suggestions.reject')} onClick={() => setOpen('reject')} />
        </HStack>
        {open === 'approve' && timeZone && <ApproveDialog item={item} preview={preview.data} timeZone={timeZone} onClose={() => setOpen(null)} />}
        {open === 'reject' && <RejectDialog item={item} onClose={() => setOpen(null)} />}
      </VStack>
    </SettingsGroup>
  );
}

/** Who decided, when, and what became of it. */
export function SuggestionDecision({ decision }: Pick<SuggestionItem, 'decision'>) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const names = useFieldNames();
  // Decided on this page, the buttons are gone, and the focus goes to the title.
  useFocusAfter(decision === null);
  if (!decision) {
    return null;
  }

  const { isApproved, workOrder, isExistingWork, reason, changes, decidedByName, decidedAt } = decision;
  return (
    <SettingsGroup title={t('suggestions.decision')}>
      <VStack gap={3}>
        <Text>{t(isApproved ? isExistingWork ? 'suggestions.wasThere' : 'suggestions.wasMade' : 'suggestions.wasRejected')}</Text>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('suggestions.decidedBy')}>{decidedByName ?? '–'}</MetadataListItem>
          <MetadataListItem label={t('suggestions.decidedAt')}>{dateTime(decidedAt)}</MetadataListItem>
          {reason && <MetadataListItem label={t('approvals.reason')}>{reason}</MetadataListItem>}
          {changes.length > 0 && <MetadataListItem label={t('suggestions.changes')}>{changes.map(names).join(', ')}</MetadataListItem>}
        </MetadataList>
        {workOrder && <Link href={workOrderAddress(workOrder.id)}>{t('suggestions.openWork', { number: workOrder.number })}</Link>}
      </VStack>
    </SettingsGroup>
  );
}
