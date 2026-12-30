import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import type { ReactNode } from 'react';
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
export function EditDialog({ title, subtitle, error, isUnsaved, isPageUnsaved = false, isSaving, saveLabel, onSave, form, onReload, isKept = false, onClose, children }: Props) {
  const { t } = useTranslation();
  const reload = () => {
    onReload();
    if (!isKept) {
      onClose();
    }
  };
  return (
    // Escape must not throw a choice away. The purpose "required" would do that too, but it turns the form into an alert.
    <Dialog isOpen onOpenChange={() => !isUnsaved && !isSaving && onClose()} width={DIALOG_WIDTH} purpose="form">
      <UnsavedChanges isUnsaved={isUnsaved || isPageUnsaved} />
      <Layout
        header={<DialogHeader title={title} subtitle={subtitle} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner
                error={error}
                endContent={isConflict(error) ? <Button label={t('common.reload')} onClick={reload} /> : undefined}
              />
              {children}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={2} hAlign="end" wrap="wrap">
              <Button label={t('common.cancel')} onClick={onClose} />
              {(form ?? onSave) && (
                <Button
                  label={saveLabel ?? t('common.save')}
                  variant="primary"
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
