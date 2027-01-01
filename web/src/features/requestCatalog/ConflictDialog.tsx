import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { differencesOf } from './differences';
import type { FormDefinition } from './form';

const DIALOG_WIDTH = 640;

interface Props {
  mine: FormDefinition;
  theirs: FormDefinition;
  isSaving: boolean;
  error: Error | null;
  onOverwrite: () => void;
  onTakeTheirs: () => void;
  onClose: () => void;
}

/** Shows what is different before one of two drafts is given up. Closing it changes nothing. */
export function ConflictDialog({ mine, theirs, isSaving, error, onOverwrite, onTakeTheirs, onClose }: Props) {
  const { t } = useTranslation();
  return (
    <Dialog isOpen onOpenChange={() => !isSaving && onClose()} width={DIALOG_WIDTH} purpose="form">
      <Layout
        header={<DialogHeader title={t('requestCatalog.conflict.title')} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              <Text>{t('requestCatalog.conflict.text')}</Text>
              <List aria-label={t('requestCatalog.conflict.list')} hasDividers>
                {differencesOf(mine, theirs).map(({ id, what, kind, name }) => (
                  <ListItem
                    key={id}
                    label={name.trim() || t(what === 'field' ? 'requestCatalog.unnamedField' : 'requestCatalog.unnamedSection')}
                    description={<Text type="supporting">{t(`requestCatalog.conflict.${kind}`)}</Text>}
                  />
                ))}
              </List>
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={2} hAlign="end" wrap="wrap">
              <Button label={t('requestCatalog.conflict.keepEditing')} variant="primary" isDisabled={isSaving} onClick={onClose} />
              <Button label={t('requestCatalog.conflict.takeTheirs')} variant="destructive" isDisabled={isSaving} onClick={onTakeTheirs} />
              <Button label={t('requestCatalog.conflict.overwrite')} variant="destructive" isLoading={isSaving} onClick={onOverwrite} />
            </HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
