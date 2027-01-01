import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';

const DIALOG_WIDTH = 640;

interface Props {
  title: string;
  subtitle?: string | undefined;
  /** Why the record cannot be read. */
  error: Error | null;
  isLoading: boolean;
  onClose: () => void;
  children: ReactNode;
}

/** One record of the outside systems. What a person can decide stands beside the reason, not in the footer. */
export function RecordDialog({ title, subtitle, error, isLoading, onClose, children }: Props) {
  const { t } = useTranslation();
  return (
    <Dialog isOpen onOpenChange={onClose} width={DIALOG_WIDTH}>
      <Layout
        header={<DialogHeader title={title} {...(subtitle && { subtitle })} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              {isLoading && <Spinner label={t('common.loading')} />}
              {children}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack hAlign="end"><Button label={t('common.close')} onClick={onClose} /></HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
