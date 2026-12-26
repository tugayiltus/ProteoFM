import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from './ProblemBanner';
import { Unconfirmed } from './Unconfirmed';

interface Props {
  label: string;
  question: string;
  onConfirm: () => Promise<unknown>;
  /** Whether the action is sent with `sendOnce`, so that a second try after a lost connection counts once. */
  isRepeatable?: boolean;
}

/** A button whose action takes something away, so that it asks first. */
export function ConfirmButton({ label, question, onConfirm, isRepeatable = false }: Props) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  const action = useMutation({ mutationFn: onConfirm, onSettled: () => setIsOpen(false) });
  return (
    <>
      <ProblemBanner error={action.error} />
      {isRepeatable && <Unconfirmed error={action.error} />}
      <Button label={label} variant="ghost" onClick={() => setIsOpen(true)} />
      <AlertDialog
        isOpen={isOpen}
        onOpenChange={setIsOpen}
        title={label}
        description={question}
        actionLabel={label}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={action.isPending}
        onAction={() => action.mutate()}
      />
    </>
  );
}
