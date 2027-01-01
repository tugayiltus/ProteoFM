import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useLocationTree } from '../locations/locations';
import { useRecipientName } from '../sla/useRecipientName';
import { useTargetName } from '../sla/useTargetName';
import { typeName, useAllRequestCategories, useAllWorkTypes } from '../workCatalog/workCatalog';
import { useStatusName } from '../workOrders/useStatusName';
import type { RuleDefinition } from './workflows';

/** One rule to read: when it acts, for which work, and what it does. */
export function RuleSummary({ definition: { trigger, condition, action } }: { definition: RuleDefinition }) {
  const { t, i18n } = useTranslation();
  const recipientName = useRecipientName();
  const statusName = useStatusName();
  const { data: locations, error: locationsError } = useLocationTree();
  const { data: types, error: typesError } = useAllWorkTypes(true);
  const { data: categories, error: categoriesError } = useAllRequestCategories();
  const error = locationsError ?? typesError ?? categoriesError;
  const { followUp } = action;
  const target = action.target ?? followUp?.target ?? null;
  const targetName = useTargetName(target);
  const { facilityId, workTypeId, categoryId, priority, status, isRequest } = condition;
  /** What a rule names can be gone since then, its name can be still on the way, or the names could not be read. */
  const nameIn = <T extends { id: string }>(items: readonly T[] | undefined, id: string, nameOf: (item: T) => string) => {
    const found = items?.find((item) => item.id === id);
    return found ? nameOf(found) : t(items ? 'requestRouting.gone' : error ? 'workflows.rules.unreadName' : 'common.loading');
  };
  const typeWith = (id: string) => nameIn(types, id, (type) => typeName(t, type));
  const isEvery = [facilityId, workTypeId, categoryId, priority, status, isRequest].every((value) => value === null || value === undefined);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('workflows.rules.trigger')}>{t(`workflows.rules.triggers.${trigger}`)}</MetadataListItem>
        {isEvery && <MetadataListItem label={t('workflows.rules.condition')}>{t('workflows.rules.every')}</MetadataListItem>}
        {status && <MetadataListItem label={t('workflows.rules.newStatus')}>{statusName(status)}</MetadataListItem>}
        {facilityId && <MetadataListItem label={t('members.site')}>{nameIn(locations, facilityId, ({ name }) => name)}</MetadataListItem>}
        {workTypeId && <MetadataListItem label={t('approvals.workType')}>{typeWith(workTypeId)}</MetadataListItem>}
        {categoryId && <MetadataListItem label={t('requests.category')}>{nameIn(categories, categoryId, ({ name }) => name)}</MetadataListItem>}
        {priority && <MetadataListItem label={t('requestCategories.priority')}>{t(`priority.${priority}`)}</MetadataListItem>}
        {typeof isRequest === 'boolean' && (
          <MetadataListItem label={t('workflows.rules.origin')}>{t(isRequest ? 'workflows.rules.request' : 'workflows.rules.notRequest')}</MetadataListItem>
        )}
        <MetadataListItem label={t('workflows.rules.action')}>{t(`workflows.rules.actions.${action.kind}`)}</MetadataListItem>
        {action.recipients && (
          <MetadataListItem label={t('workflows.rules.recipients')}>
            {new Intl.ListFormat(i18n.language).format(action.recipients.map(recipientName))}
          </MetadataListItem>
        )}
        {followUp && (
          <>
            <MetadataListItem label={t('workflows.rules.followUp.title')}>{followUp.title}</MetadataListItem>
            <MetadataListItem label={t('workflows.rules.followUp.description')}>
              <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{followUp.description}</Text>
            </MetadataListItem>
            <MetadataListItem label={t('approvals.workType')}>{typeWith(followUp.workTypeId)}</MetadataListItem>
            <MetadataListItem label={t('workflows.rules.followUp.priority')}>{t(`priority.${followUp.priority}`)}</MetadataListItem>
            {typeof followUp.dueInDays === 'number' && (
              <MetadataListItem label={t('workflows.rules.followUp.days')}>{String(followUp.dueInDays)}</MetadataListItem>
            )}
          </>
        )}
        {action.kind !== 'Notify' && (
          <MetadataListItem label={t('workflows.rules.targetKind')}>{target ? targetName : t('workflows.rules.nobody')}</MetadataListItem>
        )}
      </MetadataList>
    </VStack>
  );
}
