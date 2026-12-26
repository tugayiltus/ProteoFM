import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { useBeforeUnload, useBlocker } from 'react-router';

/** The page, its section and what it is about. Another section takes the inputs away as well. */
function placeOf({ pathname, search }: { pathname: string; search: string }, subjects: readonly string[]) {
  const parts = new URLSearchParams(search);
  return JSON.stringify([pathname, ...['tab', ...subjects].map((name) => parts.get(name) ?? '')]);
}

const NO_SUBJECTS: readonly string[] = [];

/** Asks before a person leaves a page whose changes are not saved. The browser asks when the tab is closed. */
export function UnsavedChanges({ isUnsaved, subjects = NO_SUBJECTS, onLeave }: {
  isUnsaved: boolean;
  /** The parts of the search in the address that name what the page is about. Another value is another page. */
  subjects?: readonly string[];
  onLeave?: () => void;
}) {
  const { t } = useTranslation();
  const blocker = useBlocker(({ currentLocation, nextLocation }) => isUnsaved && placeOf(currentLocation, subjects) !== placeOf(nextLocation, subjects));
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
      onAction={() => {
        onLeave?.();
        blocker.proceed?.();
      }}
    />
  );
}
