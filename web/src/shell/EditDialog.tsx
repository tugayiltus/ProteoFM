import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../api/queries';
import { ProblemBanner } from './ProblemBanner';
import { UnsavedChanges } from './UnsavedChanges';

const DIALOG_WIDTH = 560;

interface Props {
  title: string;
  subtitle?: string;
  error: Error | null;
  isUnsaved: boolean;
  /** Whether the page behind the dialog has unsaved changes of its own. Only one of the two can ask before the person leaves. */
  isPageUnsaved?: boolean;
  isSaving: boolean;
  /** What the save button says when it does more than save. */
  saveLabel?: string;
  /** Whether saving takes something away for good or refuses it. */
  isDestructive?: boolean;
  /** What the button that only closes says, where "Cancel" could be taken for the action of the dialog. */
  cancelLabel?: string;
  /** Saves without a form. */
  onSave?: () => void;
  /** The id of the form that the save button sends. Without a form and `onSave` there is nothing to save, and no button for it. */
  form?: string;
  /** Reads the list again after another person has changed the record. */
  onReload: () => void;
  /** Whether the dialog stays open with its entries after that. */
  isKept?: boolean;
  onClose: () => void;
  children: ReactNode;
}

/** A dialog that changes one record and never throws a change away without a question. */
export function EditDialog({
  title, subtitle, error, isUnsaved, isPageUnsaved = false, isSaving, saveLabel, isDestructive = false, cancelLabel, onSave, form, onReload, isKept = false, onClose, children,
}: Props) {
  const { t } = useTranslation();
  const [asked, setAsked] = useState<'close' | 'reload' | null>(null);
  const losesEntries = isUnsaved && !isKept;
  const close = () => (isUnsaved ? setAsked('close') : onClose());
  const reload = () => {
    setAsked(null);
    onReload();
    if (!isKept) {
      onClose();
    }
  };
  return (
    // Escape does the same as the cancel button. While the change is sent, neither closes the dialog, so that an error is seen.
    <Dialog isOpen onOpenChange={() => !isSaving && close()} width={DIALOG_WIDTH} purpose="form">
      <UnsavedChanges isUnsaved={isUnsaved || isPageUnsaved} />
      <AlertDialog
        isOpen={asked === 'close'}
        onOpenChange={() => setAsked(null)}
        title={t('unsaved.closeTitle')}
        description={t('unsaved.closeText')}
        actionLabel={t('unsaved.close')}
        cancelLabel={t('unsaved.keepEditing')}
        onAction={onClose}
      />
      <AlertDialog
        isOpen={asked === 'reload'}
        onOpenChange={() => setAsked(null)}
        title={t('unsaved.reloadTitle')}
        description={t('unsaved.reloadText')}
        actionLabel={t('unsaved.reload')}
        cancelLabel={t('unsaved.keepEditing')}
        onAction={reload}
      />
      <Layout
        header={<DialogHeader title={title} subtitle={subtitle} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner
                error={error}
                endContent={isConflict(error) ? <Button label={t('common.reload')} onClick={losesEntries ? () => setAsked('reload') : reload} /> : undefined}
              />
              {children}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={2} hAlign="end" wrap="wrap">
              <Button label={cancelLabel ?? t('common.cancel')} isDisabled={isSaving} onClick={close} />
              {(form ?? onSave) && (
                <Button
                  label={saveLabel ?? t('common.save')}
                  variant={isDestructive ? 'destructive' : 'primary'}
                  isLoading={isSaving}
                  {...(form ? { type: 'submit' as const, form } : { onClick: onSave })}
                />
              )}
            </HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
