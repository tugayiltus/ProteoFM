import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useIncidentSteps, type IncidentDetails } from './incidents';

const VERDICTS = ['Accepted', 'SentBack'] as const;

/** The word of the supervisor about an incident that somebody resolved. */
export function IncidentReviewDialog({ incident, onSaved, onClose }: { incident: IncidentDetails; onSaved: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { review, refresh } = useIncidentSteps();
  // The review counts for what the person has read, also when the page behind it is read again.
  const [{ id, version, item }] = useState(incident);
  const form = useForm({
    initial: { verdict: '', text: '' },
    required: ({ verdict }) => (verdict === 'SentBack' ? ['verdict', 'text'] : ['verdict']),
    submit: async ({ verdict, text }) => {
      await review(id, { version, isAccepted: verdict === 'Accepted', text: text.trim() || null });
      onSaved();
    },
  });
  const verdict = form.field('verdict');
  return (
    <EditDialog
      title={t('incidents.review')}
      subtitle={item.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RadioList
            label={t('incidents.verdict')}
            value={verdict.value}
            onChange={verdict.onChange}
            isRequired
            {...(verdict.status && { status: verdict.status })}
          >
            {VERDICTS.map((one) => (
              <RadioListItem key={one} value={one} label={t(`incidents.verdicts.${one}`)} description={t(`incidents.verdictHelp.${one}`)} />
            ))}
          </RadioList>
          <TextArea {...form.field('text')} label={t('incidents.reviewText')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
