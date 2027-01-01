import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { Breaches } from './Breaches';
import { DocumentDialog } from './DocumentDialog';
import { Documents } from './Documents';
import { EvidenceExport } from './EvidenceExport';
import { ObligationCounts, ObligationFacts } from './ObligationFacts';
import { Periods } from './Periods';
import { RefuseThresholdDialog } from './RefuseThresholdDialog';
import { ThresholdDialog } from './ThresholdDialog';
import { Thresholds } from './Thresholds';
import { obligationAddress, OBLIGATIONS_ADDRESS, useObligation, type DocumentItem, type ThresholdItem } from './environment';

type Step = { kind: 'limit' } | { kind: 'refuse'; threshold: ThresholdItem } | { kind: 'document'; renewed: DocumentItem | null };

function Obligation({ id }: { id: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useObligation(id);
  const [step, setStep] = useState<Step | null>(null);
  const [hasSaved, setHasSaved] = useState(false);
  const ask = (next: Step) => {
    setHasSaved(false);
    setStep(next);
  };
  const close = () => setStep(null);
  const saved = () => {
    setHasSaved(true);
    close();
  };
  useFocusAfter(step !== null);
  return (
    <Page
      title={data?.item.name ?? t('environment.one')}
      actions={(
        <>
          {data?.canChange && <Button label={t('environment.edit')} href={`${obligationAddress(id)}/edit`} />}
          <Link href={OBLIGATIONS_ADDRESS}>{t('environment.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <DetailColumns
          facts={(
            <>
              <ObligationFacts item={data.item} />
              <ObligationCounts counts={data.item.counts} />
            </>
          )}
        >
          {hasSaved && <Done text={t('common.saved')} />}
          <Thresholds
            obligation={data}
            onAdd={() => ask({ kind: 'limit' })}
            onRefuse={(threshold) => ask({ kind: 'refuse', threshold })}
            onSaved={setHasSaved}
          />
          <Documents
            obligation={data}
            onAdd={() => ask({ kind: 'document', renewed: null })}
            onRenew={(renewed) => ask({ kind: 'document', renewed })}
          />
          <Periods obligationId={id} canRecord={data.canRecord} />
          <Breaches obligation={data} />
          {isAllowedIn(account, 'ManageWorkOrders', data.item.facilityId) && <EvidenceExport site={data.item.facilityId} />}
          {step?.kind === 'limit' && <ThresholdDialog item={data.item} onSaved={saved} onClose={close} />}
          {step?.kind === 'refuse' && <RefuseThresholdDialog item={data.item} threshold={step.threshold} onSaved={saved} onClose={close} />}
          {step?.kind === 'document' && <DocumentDialog item={data.item} renewed={step.renewed} onSaved={saved} onClose={close} />}
        </DetailColumns>
      )}
    </Page>
  );
}

/** One obligation: what has to be recorded, its limits, its documents and the result of each period. */
export default function ObligationPage() {
  const { id = '' } = useParams();
  return <Obligation key={id} id={id} />;
}
