import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useRef, useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from './ProblemBanner';
import { Unconfirmed } from './Unconfirmed';
import { useFocusAfterQuestion } from './useFocusAfter';

interface Props {
  label: string;
  /** A shorter text on the button, where its row has no room for the label. */
  children?: ReactNode;
  /** Whether the action only records something, so that it does not look like a removal. */
  isNeutral?: boolean;
  question: string;
  onConfirm: () => Promise<unknown>;
  /** Whether the action is sent with `sendOnce`, so that a second try after a lost connection counts once. */
  isRepeatable?: boolean;
  /** What the question is about. When that changes behind the open question, the question closes, and an error stays. */
  subject?: string;
  /** Reads again what the question tells. The question opens only after that, and not at all when it fails. */
  beforeOpen?: () => Promise<unknown>;
}

/** A button whose action takes something away or cannot be taken back, so that it asks first. When the action takes the button away too, the focus is led on. */
export function ConfirmButton({ label, question, onConfirm, isRepeatable = false, subject = '', beforeOpen, isNeutral = false, children }: Props) {
  const { t } = useTranslation();
  const [asked, setAsked] = useState<string | null>(null);
  const action = useMutation({ mutationFn: onConfirm, onSettled: () => setAsked(null) });
  const opening = useMutation({ mutationFn: async () => beforeOpen?.(), onSuccess: () => setAsked(subject) });
  const button = useRef<HTMLButtonElement>(null);
  const dialog = useRef<HTMLDialogElement>(null);
  useFocusAfterQuestion(button, dialog);
  const open = () => {
    action.reset();
    opening.mutate();
  };
  return (
    <>
      <ProblemBanner error={opening.error ?? action.error} />
      {isRepeatable && <Unconfirmed error={action.error} />}
      {/* In a column of a form the button would stretch, and its text would stand in the middle. */}
      <HStack>
        <Button ref={button} label={label} variant="ghost" isLoading={opening.isPending || action.isPending} onClick={beforeOpen ? open : () => setAsked(subject)}>{children}</Button>
      </HStack>
      <AlertDialog
        ref={dialog}
        isOpen={asked === subject}
        onOpenChange={() => setAsked(null)}
        title={label}
        description={question}
        actionLabel={label}
        actionVariant={isNeutral ? 'primary' : 'destructive'}
        cancelLabel={t('common.cancel')}
        isActionLoading={action.isPending}
        onAction={() => action.mutate()}
      />
    </>
  );
}
