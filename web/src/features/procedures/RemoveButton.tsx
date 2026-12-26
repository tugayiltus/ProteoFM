import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';

interface Props {
  label: string;
  /** What is removed, for the title of the question. */
  name: string;
  /** What is lost by it. Without it nobody is asked. */
  question: string | null;
  onRemove: () => void;
  children?: ReactNode;
}

/** Removes a part of the form, and asks first when other parts depend on it. */
export function RemoveButton({ label, name, question, onRemove, children }: Props) {
  const { t } = useTranslation();
  const [isAsking, setIsAsking] = useState(false);
  return (
    <>
      <Button label={label} variant="ghost" onClick={() => (question === null ? onRemove() : setIsAsking(true))}>{children}</Button>
      {question !== null && (
        <AlertDialog
          isOpen={isAsking}
          onOpenChange={setIsAsking}
          title={t('procedures.removal.title', { name })}
          description={question}
          actionLabel={t('common.remove')}
          actionVariant="destructive"
          cancelLabel={t('common.cancel')}
          onAction={() => {
            setIsAsking(false);
            onRemove();
          }}
        />
      )}
    </>
  );
}
