import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { RuleDetails } from './RuleDetails';
import { RuleList } from './RuleList';
import { inOrder, ROUTING_ADDRESS, useRoutingVersion, type Rule } from './routing';
import { useRoutingNames } from './useRoutingNames';

const COLUMN_WIDTH = 280;

function Rules({ rules }: { rules: readonly Rule[] }) {
  const { t } = useTranslation();
  const names = useRoutingNames(rules);
  const [place, setPlace] = useState<{ id: string | null; visit: number }>({ id: null, visit: 0 });
  const heading = useFocusOnVisit(place.visit);
  const chosen = rules.find(({ id }) => id === place.id);
  return (
    <VStack gap={4}>
      <ProblemBanner error={names.error} />
      <Grid columns={{ minWidth: COLUMN_WIDTH, max: 2 }} gap={6} align="start">
        <RuleList rules={rules} chosen={chosen?.id ?? null} faulty={[]} onChoose={(id) => setPlace(({ visit }) => ({ id, visit: visit + 1 }))} />
        {chosen ? (
          <VStack gap={4}>
            <Heading ref={heading} tabIndex={-1} level={3} accessibilityLevel={2}>{chosen.name}</Heading>
            <RuleDetails rule={chosen} names={names} />
          </VStack>
        ) : <EmptyState title={t('requestRouting.choose')} />}
      </Grid>
    </VStack>
  );
}

/** The rules of one publication. Requests keep the version with which they were sent. */
export default function RoutingVersionPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { number = '' } = useParams();
  const { data, error } = useRoutingVersion(Number(number));
  return (
    <Page title={t('requestRouting.versionTitle', { number })} actions={<Link href={ROUTING_ADDRESS}>{t('requestRouting.toRules')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Text color="secondary">{t('requestRouting.publishedAt', { time: dateTime(data.publishedAt) })}</Text>}
      {data && <Rules rules={inOrder(data.rules)} />}
    </Page>
  );
}
