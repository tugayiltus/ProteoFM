import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import type { Entry } from '../assets/assets';
import { isOfType } from '../requestCatalog/form';
import { rankOf, type Rule } from './routing';
import type { RoutingNames } from './useRoutingNames';
import { useServiceForm } from './useServiceForm';

/** One rule to read: when it holds, who gets the work and who has to agree. */
export function RuleDetails({ rule, names }: { rule: Rule; names: RoutingNames }) {
  const { t } = useTranslation();
  const { conditions, result: { target, estimateMinutes, approvers } } = rule;
  const { fields, error } = useServiceForm(names, conditions.definitionId ?? null);
  /** What a rule names can be gone since then, or its name is still on the way. */
  const nameIn = (entries: readonly Entry[] | undefined, id: string) => (
    entries ? entries.find((entry) => entry.id === id)?.label ?? t('requestRouting.gone') : t('common.loading')
  );
  const assetName = (id: string) => {
    const asset = names.asset(id);
    return asset === undefined ? t('common.loading') : asset?.label ?? t('requestRouting.gone');
  };
  const asked = (conditions.answers ?? []).map(({ fieldId, optionId, yes }) => {
    const field = fields?.find(({ id }) => id === fieldId);
    const option = field && isOfType(field, 'singleChoice', 'multipleChoice') ? field.options.find(({ id }) => id === optionId)?.label : undefined;
    const answer = typeof yes === 'boolean' ? t(yes ? 'common.yes' : 'common.no') : option ?? t('requestRouting.gone');
    return { key: fieldId, label: field?.label ?? t('requestRouting.gone'), text: answer };
  });
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      <VStack gap={2}>
        <Text weight="semibold">{t('requestRouting.conditions')}</Text>
        {rankOf(rule) === 0 && <Text>{t('requestRouting.everyRequest')}</Text>}
        {rankOf(rule) > 0 && (
          <MetadataList label={HALF_FOR_LABELS}>
            {conditions.facilityId && <MetadataListItem label={t('members.site')}>{nameIn(names.facilities, conditions.facilityId)}</MetadataListItem>}
            {conditions.categoryId && <MetadataListItem label={t('requests.category')}>{nameIn(names.categories, conditions.categoryId)}</MetadataListItem>}
            {conditions.definitionId && (
              <MetadataListItem label={t('requestRouting.service')}>{nameIn(names.serviceEntries, conditions.definitionId)}</MetadataListItem>
            )}
            {conditions.assetId && <MetadataListItem label={t('requests.asset')}>{assetName(conditions.assetId)}</MetadataListItem>}
            {conditions.departmentId && (
              <MetadataListItem label={t('requestRouting.requesterDepartment')}>{nameIn(names.departments, conditions.departmentId)}</MetadataListItem>
            )}
            {asked.map(({ key, label, text }) => <MetadataListItem key={key} label={label}>{text}</MetadataListItem>)}
          </MetadataList>
        )}
      </VStack>
      <VStack gap={2}>
        <Text weight="semibold">{t('requestRouting.result')}</Text>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('workOrders.responsible')}>{target.assigneeId ? nameIn(names.personEntries, target.assigneeId) : '–'}</MetadataListItem>
          {target.teamId && <MetadataListItem label={t('approvals.team')}>{nameIn(names.teams, target.teamId)}</MetadataListItem>}
          {target.departmentId && (
            <MetadataListItem label={t('departments.department')}>{nameIn(names.departments, target.departmentId)}</MetadataListItem>
          )}
          {typeof estimateMinutes === 'number' && (
            <MetadataListItem label={t('workOrders.estimate')}>{t('requestRouting.minutes', { count: estimateMinutes })}</MetadataListItem>
          )}
        </MetadataList>
      </VStack>
      {approvers && approvers.length > 0 ? (
        <List header={<Text weight="semibold">{t('requestRouting.approvers')}</Text>} aria-label={t('requestRouting.approvers')} listStyle="decimal" density="compact">
          {approvers.map(({ approverId, allowedMinutes }) => (
            <ListItem
              key={approverId}
              label={nameIn(names.personEntries, approverId)}
              description={<Text type="supporting">{typeof allowedMinutes === 'number' ? t('requestRouting.within', { count: allowedMinutes }) : t('requestRouting.noLimit')}</Text>}
            />
          ))}
        </List>
      ) : <Text color="secondary">{t('requestRouting.noApprovers')}</Text>}
    </VStack>
  );
}
