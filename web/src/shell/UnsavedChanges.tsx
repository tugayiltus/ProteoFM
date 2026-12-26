import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { useCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { useBeforeUnload, useBlocker } from 'react-router';

/** The page and its section. Another section takes the inputs away as well. */
const placeOf = ({ pathname, search }: { pathname: string; search: string }) => `${pathname} ${new URLSearchParams(search).get('tab') ?? ''}`;

/** Asks before a person leaves a page whose changes are not saved. The browser asks when the tab is closed. */
export function UnsavedChanges({ isUnsaved, onLeave }: { isUnsaved: boolean; onLeave?: () => void }) {
  const { t } = useTranslation();
  const blocker = useBlocker(({ currentLocation, nextLocation }) => isUnsaved && placeOf(currentLocation) !== placeOf(nextLocation));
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
