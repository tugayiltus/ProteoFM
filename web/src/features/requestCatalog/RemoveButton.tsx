import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { fieldsAsking } from './conditions';
import type { FormDefinition } from './form';

interface Props {
  label: string;
  /** What is removed, for the title of the question. */
  name: string;
  definition: FormDefinition;
  /** The fields that go, or the field whose option goes. */
  fieldIds: string[];
  optionId?: string;
  /** Whether the fields go with the part they stand in, so that the person has to know their number. */
  isSection?: boolean;
  onRemove: () => void;
}

/** Removes a part of the form, and asks first when other parts depend on it or go with it. */
export function RemoveButton({ label, name, definition, fieldIds, optionId, isSection = false, onRemove }: Props) {
  const { t } = useTranslation();
  const [isAsking, setIsAsking] = useState(false);
  const names = fieldsAsking(definition, fieldIds, optionId).map((field) => field.label.trim() || t('requestCatalog.unnamedField')).join(', ');
  const question = [
    isSection && fieldIds.length > 0 && t('requestCatalog.removal.fields', { count: fieldIds.length }),
    names && t('requestCatalog.removal.asked', { names }),
  ].filter(Boolean).join(' ');
  return (
    <>
      <Button label={label} variant="ghost" onClick={() => (question ? setIsAsking(true) : onRemove())}>{t('common.remove')}</Button>
      <AlertDialog
        isOpen={isAsking}
        onOpenChange={setIsAsking}
        title={t('requestCatalog.removal.title', { name })}
        description={question}
        actionLabel={t('common.remove')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        onAction={() => {
          setIsAsking(false);
          onRemove();
        }}
      />
    </>
  );
}
