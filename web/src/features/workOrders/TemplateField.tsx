import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { TemplatePicker, type TemplateEntry } from './TemplatePicker';
import type { WorkOrderTemplateItem } from './templates';

interface Props {
  value: WorkOrderTemplateItem | null;
  isFilled: boolean;
  /** Fills the form. Without a template the values stay, and only the link to the template goes. */
  onChange: (template: WorkOrderTemplateItem | null) => void;
  status: ReturnType<Form<string>['field']>['status'];
}

/** Fills the form from a template. It asks first when that would replace something. */
export function TemplateField({ value, isFilled, onChange, status }: Props) {
  const { t } = useTranslation();
  const [asked, setAsked] = useState<WorkOrderTemplateItem | null>(null);
  const choose = (choice: TemplateEntry | null) => {
    if (choice?.template && isFilled) {
      setAsked(choice.template);
    } else {
      onChange(choice?.template ?? null);
    }
  };
  return (
    <>
      <TemplatePicker value={value && { id: value.id, label: value.name, template: value }} onChange={choose} status={status} />
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={t('templates.replaceTitle')}
        description={t('templates.replaceQuestion')}
        actionLabel={t('templates.replace')}
        cancelLabel={t('common.cancel')}
        onAction={() => {
          if (asked) {
            onChange(asked);
            setAsked(null);
          }
        }}
      />
    </>
  );
}
