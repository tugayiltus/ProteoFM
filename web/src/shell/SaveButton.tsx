import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/Stack';
import { useEffect, useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from './Done';

interface Props {
  isPending: boolean;
  /** Whether the values in the form are the ones that were saved last. */
  isSaved: boolean;
}

/** Saves the form of a page and answers beside the button. A form that starts again with the saved values gets the focus back here. */
export function SaveButton({ isPending, isSaved }: Props) {
  const { t } = useTranslation();
  const button = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (isSaved && document.activeElement === document.body) {
      button.current?.focus();
    }
  }, [isSaved]);
  return (
    <VStack gap={2} hAlign="start">
      <Button ref={button} label={t('common.save')} type="submit" variant="primary" isLoading={isPending} />
      {isSaved && <Done text={t('common.saved')} />}
    </VStack>
  );
}
