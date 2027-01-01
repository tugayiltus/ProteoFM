import { Button } from '@astryxdesign/core/Button';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { textOf, type Rule } from './routing';

const DIALOG_WIDTH = 640;

/** The rules that are not the same on both sides. */
function differencesOf(mine: readonly Rule[], theirs: readonly Rule[]) {
  const others = new Map(theirs.map((rule) => [rule.id, rule]));
  const own = new Set(mine.map(({ id }) => id));
  return [
    ...mine.flatMap((rule) => {
      const other = others.get(rule.id);
      return other && textOf([rule]) === textOf([other]) ? [] : [{ rule, kind: other ? 'both' as const : 'mine' as const }];
    }),
    ...theirs.filter(({ id }) => !own.has(id)).map((rule) => ({ rule, kind: 'theirs' as const })),
  ];
}

interface Props {
  mine: readonly Rule[];
  theirs: readonly Rule[];
  isSaving: boolean;
  error: Error | null;
  onOverwrite: () => void;
  onTakeTheirs: () => void;
  onClose: () => void;
}

/** Shows what is different before the rules of one side are given up. Closing it changes nothing. */
export function RuleConflictDialog({ mine, theirs, isSaving, error, onOverwrite, onTakeTheirs, onClose }: Props) {
  const { t } = useTranslation();
  return (
    <Dialog isOpen onOpenChange={() => !isSaving && onClose()} width={DIALOG_WIDTH} purpose="form">
      <Layout
        header={<DialogHeader title={t('requestRouting.conflict.title')} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner error={error} />
              <Text>{t('requestCatalog.conflict.text')}</Text>
              <List aria-label={t('requestCatalog.conflict.list')} hasDividers>
                {differencesOf(mine, theirs).map(({ rule, kind }) => (
                  <ListItem key={rule.id} label={rule.name.trim() || t('requestRouting.unnamed')} description={<Text type="supporting">{t(`requestRouting.conflict.${kind}`)}</Text>} />
                ))}
              </List>
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={2} hAlign="end" wrap="wrap">
              <Button label={t('requestCatalog.conflict.keepEditing')} variant="primary" isDisabled={isSaving} onClick={onClose} />
              <Button label={t('requestRouting.conflict.takeTheirs')} variant="destructive" isDisabled={isSaving} onClick={onTakeTheirs} />
              <Button label={t('requestRouting.conflict.overwrite')} variant="destructive" isLoading={isSaving} onClick={onOverwrite} />
            </HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
