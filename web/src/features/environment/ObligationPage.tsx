import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Documents } from './Documents';
import { ObligationCounts, ObligationFacts } from './ObligationFacts';
import { Periods } from './Periods';
import { Thresholds } from './Thresholds';
import { OBLIGATIONS_ADDRESS, useObligation } from './environment';

function Obligation({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useObligation(id);
  return (
    <Page title={data?.item.name ?? t('environment.one')} actions={<Link href={OBLIGATIONS_ADDRESS}>{t('environment.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <ObligationFacts item={data.item} />
          <ObligationCounts counts={data.item.counts} />
          <Thresholds obligation={data} />
          <Documents obligation={data} />
          <Periods obligationId={id} />
        </VStack>
      )}
    </Page>
  );
}

/** One obligation: what has to be recorded, its limits, its documents and the result of each period. */
export default function ObligationPage() {
  const { id = '' } = useParams();
  return <Obligation key={id} id={id} />;
}
