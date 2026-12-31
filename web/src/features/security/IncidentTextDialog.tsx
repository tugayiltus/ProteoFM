import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useIncidentSteps, type IncidentDetails } from './incidents';

export type TextStep = 'respond' | 'resolve';

interface Props { incident: IncidentDetails; step: TextStep; onSaved: () => void; onClose: () => void }

/** Writes down what somebody did about an incident, or how it was resolved. */
export function IncidentTextDialog({ incident: { id, item }, step, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const steps = useIncidentSteps();
  const form = useForm({
    initial: { text: '' },
    required: ['text'],
    submit: async ({ text }) => {
      await steps[step](id, text.trim());
      onSaved();
    },
  });
  return (
    <EditDialog
      title={t(`incidents.${step}`)}
      subtitle={item.title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void steps.refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <TextArea {...form.field('text')} label={t(`incidents.${step}Text`)} description={t(`incidents.${step}Help`)} />
      </form>
    </EditDialog>
  );
}
