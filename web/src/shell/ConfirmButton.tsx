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
  /** What the question is about. When that changes behind the open question, the question closes, and an error stays. */
  subject?: string;
}

/** A button whose action takes something away, so that it asks first. */
export function ConfirmButton({ label, question, onConfirm, isRepeatable = false, subject = '' }: Props) {
  const { t } = useTranslation();
  const [asked, setAsked] = useState<string | null>(null);
  const action = useMutation({ mutationFn: onConfirm, onSettled: () => setAsked(null) });
  return (
    <>
      <ProblemBanner error={action.error} />
      {isRepeatable && <Unconfirmed error={action.error} />}
      <Button label={label} variant="ghost" onClick={() => setAsked(subject)} />
      <AlertDialog
        isOpen={asked === subject}
        onOpenChange={() => setAsked(null)}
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
