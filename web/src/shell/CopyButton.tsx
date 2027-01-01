import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from './Done';

interface Props {
  text: string;
  /** What is copied, where more than one button of this kind stands on the page. */
  label?: string;
  /** A shorter text on the button, where its row has no room for the label. */
  children?: ReactNode;
  onCopied?: () => void;
}

/** Copies a text that is shown beside it, and tells whether that has worked. */
export function CopyButton({ text, label, children, onCopied }: Props) {
  const { t } = useTranslation();
  const [copy, setCopy] = useState<'none' | 'copied' | 'refused'>('none');
  const copyText = async () => {
    try {
      await navigator.clipboard.writeText(text);
      setCopy('copied');
      onCopied?.();
    } catch {
      // Without a secure connection or the permission the browser refuses. The page says so, and the text can still be selected.
      setCopy('refused');
    }
  };
  return (
    <>
      <HStack><Button label={label ?? t('common.copy')} onClick={() => void copyText()}>{children}</Button></HStack>
      {copy === 'copied' && <Done text={t('common.copied')} />}
      {copy === 'refused' && <Banner role="alert" status="error" container="card" title={t('common.notCopied')} />}
    </>
  );
}
