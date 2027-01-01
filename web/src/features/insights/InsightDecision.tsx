import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { AcceptDialog, EditTextDialog, RejectInsightDialog } from './InsightDialogs';
import type { InsightItem } from './insights';

function NoteText({ text, language }: Pick<InsightItem, 'text' | 'language'>) {
  return <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}><span lang={language}>{text}</span></Text>;
}

/** The question to the person: keep the text as a note, or not. Neither of the two does anything in the building. */
function Question({ item }: { item: InsightItem }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<'edit' | 'reject' | 'accept' | null>(null);
  const { text, language, explanations } = item;
  const isEdited = text !== explanations.join('\n');
  const close = () => setOpen(null);
  return (
    <SettingsGroup title={t('insights.decide')} help={t('insights.decideHelp')}>
      <VStack gap={3}>
        {isEdited && <Text weight="semibold">{t('insights.edited')}</Text>}
        {isEdited && <NoteText text={text} language={language} />}
        <HStack gap={2} wrap="wrap">
          <Button variant="primary" label={t('insights.accept')} onClick={() => setOpen('accept')} />
          <Button label={t('insights.editText')} onClick={() => setOpen('edit')} />
          <Button label={t('insights.reject')} onClick={() => setOpen('reject')} />
        </HStack>
        {open === 'accept' && <AcceptDialog item={item} onClose={close} />}
        {open === 'edit' && <EditTextDialog item={item} onClose={close} />}
        {open === 'reject' && <RejectInsightDialog item={item} onClose={close} />}
      </VStack>
    </SettingsGroup>
  );
}

/** What a person made of the run. A decision is final, and the page says how to go on. */
export function InsightDecision({ item }: { item: InsightItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { decision, state, text, language, reason, decidedAt } = item;
  // Decided on this page, the buttons are gone, and the focus goes to the title.
  useFocusAfter(decision === 'Open');
  if (decision === 'Open') {
    return state === 'Done' ? <Question item={item} /> : null;
  }

  return (
    <SettingsGroup title={t('suggestions.decision')} help={t('insights.finalHelp')}>
      <VStack gap={3}>
        <Text>{t(decision === 'Accepted' ? 'insights.wasAccepted' : 'insights.wasRejected')}</Text>
        {decision === 'Accepted' && <NoteText text={text} language={language} />}
        <MetadataList label={HALF_FOR_LABELS}>
          {decidedAt && <MetadataListItem label={t('suggestions.decidedAt')}>{dateTime(decidedAt)}</MetadataListItem>}
          {reason && <MetadataListItem label={t('approvals.reason')}>{reason}</MetadataListItem>}
        </MetadataList>
      </VStack>
    </SettingsGroup>
  );
}
