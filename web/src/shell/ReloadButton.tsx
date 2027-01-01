import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';

/** Loads what somebody else has saved into the form of a page, and asks before that replaces what was typed. */
export function ReloadButton({ isUnsaved, onReload }: { isUnsaved: boolean; onReload: () => void }) {
  const { t } = useTranslation();
  const [isAsked, setIsAsked] = useState(false);
  return (
    <>
      <Button label={t('common.reload')} onClick={isUnsaved ? () => setIsAsked(true) : onReload} />
      <AlertDialog
        isOpen={isAsked}
        onOpenChange={setIsAsked}
        title={t('unsaved.reloadTitle')}
        description={t('unsaved.reloadPageText')}
        actionLabel={t('unsaved.reloadPage')}
        cancelLabel={t('unsaved.keepEditing')}
        onAction={() => {
          setIsAsked(false);
          onReload();
        }}
      />
    </>
  );
}
