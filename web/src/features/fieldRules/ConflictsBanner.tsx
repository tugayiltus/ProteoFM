import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { typeName, useFieldRuleConflicts } from '../workCatalog/workCatalog';
import { rulesAddress, type FieldRuleFault } from './fieldRules';

/** The categories that contradict, each once. */
const categoriesOf = (faults: readonly FieldRuleFault[]) =>
  [...new Set(faults.flatMap(({ kind, categoryName }) => (kind === 'CategoryConflict' && categoryName ? [categoryName] : [])))].join(', ');

/**
 * Published rules stay as they are when a category, a team or a person changes later. Whoever manages them has to know that they do not fit
 * any more. Without a type the banner names every type.
 */
export function ConflictsBanner({ typeId }: { typeId?: string }) {
  const { t } = useTranslation();
  const { data, error } = useFieldRuleConflicts();
  const conflicts = (data ?? []).filter(({ workTypeId }) => !typeId || workTypeId === typeId);
  if (conflicts.length === 0) {
    return <ProblemBanner error={error} />;
  }

  return (
    <Banner
      status="warning" container="card" collapsible={false}
      title={t('fieldRules.conflictsTitle')} description={t('fieldRules.conflictsHelp')}
    >
      <List aria-label={t('fieldRules.conflictsTitle')} density="compact">
        {conflicts.map(({ workTypeId, workTypeKey, workTypeName, number, faults }) => {
          const name = typeName(t, { key: workTypeKey, name: workTypeName });
          const categories = categoriesOf(faults);
          const hasOthers = faults.some(({ kind }) => kind !== 'CategoryConflict');
          return (
            <ListItem
              key={workTypeId}
              label={typeId ? t('fieldRules.version', { number }) : <Link href={rulesAddress(workTypeId)}>{name}</Link>}
              description={(
                <VStack gap={1}>
                  {categories && <Text type="supporting">{t('fieldRules.contradicts', { categories })}</Text>}
                  {hasOthers && <Text type="supporting">{t('fieldRules.targetGone')}</Text>}
                </VStack>
              )}
            />
          );
        })}
      </List>
    </Banner>
  );
}
