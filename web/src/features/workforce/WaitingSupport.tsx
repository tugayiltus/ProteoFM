import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../reports/useAmounts';
import { useWaitingSupport } from '../workOrders/support';
import { workOrderAddress } from '../workOrders/workOrders';

/** Who in the site asks for support or for a handover. The page of the work has the history and the decision. */
export function WaitingSupport({ site }: { site: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { count } = useAmounts();
  const { data, error } = useWaitingSupport(site);
  if (!error && !data?.total) {
    return null;
  }

  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('dashboard.figure', { name: t('support.waiting'), count: count(data?.total ?? 0) })}</Heading>
      <ProblemBanner error={error} />
      <List hasDividers aria-label={t('support.waiting')}>
        {(data?.items ?? []).map(({ id, workOrderId, number, title, kind, personName, need, createdAt }) => (
          <ListItem
            key={id}
            href={workOrderAddress(workOrderId)}
            label={`${number} · ${title}`}
            description={(
              <VStack gap={0}>
                <Text>{`${t(`support.kinds.${kind}`)}: ${need}`}</Text>
                <Text color="secondary">{t('support.byAt', { name: personName ?? t('workPage.formerMember'), time: dateTime(createdAt) })}</Text>
              </VStack>
            )}
          />
        ))}
      </List>
    </VStack>
  );
}
