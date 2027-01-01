import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useFocusAfterQuestion } from '../../shell/useFocusAfter';

interface Props {
  label: string;
  /** The word on the button of the question, when the label names the plan too. */
  actionLabel?: string;
  question: string;
  variant?: 'primary';
  isPending: boolean;
  /** Takes the step, and calls `onSettled` when there is an answer. */
  onConfirm: (options: { onSettled: () => void }) => void;
}

/** A step that makes a plan create work again, so that it asks first. It takes nothing away, so the answer is no warning. */
export function StepButton({ label, actionLabel = label, question, variant, isPending, onConfirm }: Props) {
  const { t } = useTranslation();
  const [isAsked, setIsAsked] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  const dialog = useRef<HTMLDialogElement>(null);
  useFocusAfterQuestion(button, dialog);
  return (
    <>
      <Button ref={button} label={label} {...(variant && { variant })} onClick={() => setIsAsked(true)} />
      <AlertDialog
        ref={dialog}
        isOpen={isAsked}
        onOpenChange={() => setIsAsked(false)}
        title={label}
        description={question}
        actionLabel={actionLabel}
        actionVariant="primary"
        cancelLabel={t('common.cancel')}
        isActionLoading={isPending}
        onAction={() => onConfirm({ onSettled: () => setIsAsked(false) })}
      />
    </>
  );
}
