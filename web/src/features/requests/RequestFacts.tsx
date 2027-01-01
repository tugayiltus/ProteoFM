import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { assetEntry, placeName } from '../assets/assets';
import { FormAnswers } from '../requestCatalog/FormAnswers';
import { TranslatedText } from '../translations/TranslatedText';
import { useStatusName } from '../workOrders/useStatusName';
import { useWorkOrder } from '../workOrders/workOrders';
import { ApprovalSteps } from './ApprovalSteps';
import { Photos } from './Photos';
import { requesterOf, type ApprovalItem } from './approvals';

/** The form of the request, read again, because the right to see it can be gone since the list was read. */
function SentForm({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useWorkOrder(id);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.form && <FormAnswers fields={data.form.fields} />}
    </>
  );
}

/** Everything about a request that a decision needs. */
export function RequestFacts({ item }: { item: ApprovalItem }) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  return (
    <>
      <TranslatedText
        kind="Work" shown="description" source={{ id: item.id, texts: { title: item.title, description: item.description } }}
      />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.place')}>{placeName(item.place)}</MetadataListItem>
        {item.asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, item.asset).label}</MetadataListItem>}
        <MetadataListItem label={t('requests.category')}>{item.categoryName}</MetadataListItem>
        <MetadataListItem label={t('approvals.requester')}>{requesterOf(t, item)}</MetadataListItem>
        {item.route && (
          <MetadataListItem label={t('approvals.rule')}>
            {t('approvals.ruleOf', { name: item.route.ruleName, number: item.route.number })}
          </MetadataListItem>
        )}
      </MetadataList>
      {item.hasForm && <SentForm id={item.id} />}
      {item.files.length > 0 && <Photos files={item.files} />}
      {item.steps.length > 0 && (
        <VStack gap={2}>
          <Text weight="semibold">{t('approvals.steps')}</Text>
          <ApprovalSteps steps={item.steps} />
        </VStack>
      )}
      {item.similar.length > 0 && (
        <List header={<Text weight="semibold">{t('approvals.similar')}</Text>} aria-label={t('approvals.similar')} density="compact">
          {item.similar.map(({ id, number, title, status }) => (
            <ListItem key={id} label={title} description={<Text type="supporting">{`${number} · ${statusName(status)}`}</Text>} />
          ))}
        </List>
      )}
    </>
  );
}
