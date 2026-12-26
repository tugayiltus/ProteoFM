import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { useBeforeUnload, useBlocker } from 'react-router';

const partOf = (search: string, name: string) => new URLSearchParams(search).get(name);

/** Asks before a person leaves a page whose changes are not saved. The browser asks when the tab is closed. */
export function UnsavedChanges({ isUnsaved, subject }: {
  isUnsaved: boolean;
  /** The part of the search in the address that names what the page is about. Another value is another page. */
  subject?: string;
}) {
  const { t } = useTranslation();
  const blocker = useBlocker(({ currentLocation, nextLocation }) => isUnsaved && (
    currentLocation.pathname !== nextLocation.pathname
    || (subject !== undefined && partOf(currentLocation.search, subject) !== partOf(nextLocation.search, subject))
  ));
  useBeforeUnload(useCallback((event: BeforeUnloadEvent) => {
    if (isUnsaved) {
      event.preventDefault();
    }
  }, [isUnsaved]));
  return (
    <AlertDialog
      isOpen={blocker.state === 'blocked'}
      onOpenChange={(isOpen) => {
        if (!isOpen) {
          blocker.reset?.();
        }
      }}
      title={t('unsaved.title')}
      description={t('unsaved.text')}
      actionLabel={t('unsaved.leave')}
      cancelLabel={t('common.cancel')}
      onAction={() => blocker.proceed?.()}
    />
  );
}
