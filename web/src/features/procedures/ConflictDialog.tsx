import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Difference } from './differences';

const DIALOG_WIDTH = 640;

interface Props {
  differences: Difference[];
  isSaving: boolean;
  error: Error | null;
  onOverwrite: () => void;
  onTakeTheirs: () => void;
  onClose: () => void;
}

/** Shows what is different before one of two drafts is given up. Closing it changes nothing. */
export function ConflictDialog({ differences, isSaving, error, onOverwrite, onTakeTheirs, onClose }: Props) {
  const { t } = useTranslation();
  return (
    <Dialog isOpen onOpenChange={() => !isSaving && onClose()} width={DIALOG_WIDTH} purpose="form">
      <Layout
        header={<DialogHeader title={t('procedures.conflict.title')} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              <Text>{t(differences.length > 0 ? 'procedures.conflict.text' : 'procedures.conflict.same')}</Text>
              {differences.length > 0 && (
                <List aria-label={t('procedures.conflict.list')} hasDividers>
                  {differences.map(({ id, what, kind, name, parts }) => (
                    <ListItem
                      key={`${what} ${id}`}
                      label={name.trim() || t(what === 'field' ? 'procedures.unnamedField' : 'procedures.unnamedSection')}
                      description={kind === 'changed'
                        ? t('procedures.conflict.changed', { parts: parts.map((part) => t(`procedures.part.${part}`)).join(', ') })
                        : t(`procedures.conflict.${kind}`)}
                    />
                  ))}
                </List>
              )}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={2} hAlign="end" wrap="wrap">
              <Button label={t('procedures.conflict.keepEditing')} isDisabled={isSaving} onClick={onClose} />
              <Button label={t('procedures.conflict.takeTheirs')} isDisabled={isSaving} onClick={onTakeTheirs} />
              <Button label={t('procedures.conflict.overwrite')} variant="primary" isLoading={isSaving} onClick={onOverwrite} />
            </HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
