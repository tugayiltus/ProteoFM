import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { problemText } from '../../shell/problemText';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, useOrgId } from '../assets/assets';
import { contentAddress } from '../files/files';
import { canWriteProcedures, editProcedureAddress } from '../procedures/procedures';
import { CopySteps } from './CopySteps';
import { StepList } from './StepList';
import { ManualBadge, Section } from './labels';
import { useManualSuggestion, type ManualSuggestionItem } from './manualSuggestions';
import { manualAddress, manualLabel } from './manuals';

const assetFilesAddress = (id: string) => `${assetAddress(id)}?tab=files`;

/** Says what became of the question. Without steps it says what to do instead. */
function Notice({ item: { state, steps } }: { item: ManualSuggestionItem }) {
  const { t } = useTranslation();
  if (state === 'Waiting') {
    return <HStack><Spinner label={t('manualSteps.notices.Waiting')} /></HStack>;
  }

  if (state === 'Done' && steps.length > 0) {
    return (
      <Banner
        role="status" status="info" container="card"
        title={t('manualSteps.found', { count: steps.length })} description={t('manualSteps.foundHelp')}
      />
    );
  }

  return (
    <Banner
      role="status" status={state === 'Failed' ? 'warning' : 'info'} container="card"
      title={t(`manualSteps.notices.${state}`)} description={t('manualSteps.byHand')}
    />
  );
}

function Details({ item }: { item: ManualSuggestionItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { assetId, assetCode, assetName, manual, steps, procedureId, copiedAt } = item;
  const { file } = manual;
  // Asking follows the site of the asset. Writing drafts counts only for the whole organization.
  const canWrite = canWriteProcedures(useSignedIn());
  const isOpen = steps.length > 0 && copiedAt === null;
  // The form goes away with its button as soon as the steps are copied.
  useFocusAfter(isOpen);
  return (
    <>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.asset')}><Link href={assetAddress(assetId)}>{`${assetCode} ${assetName}`}</Link></MetadataListItem>
        <MetadataListItem label={t('manuals.one')}><Link href={manualAddress(manual.id)}>{manualLabel(manual)}</Link></MetadataListItem>
        <MetadataListItem label={t('locations.state')}><ManualBadge manual={manual} /></MetadataListItem>
      </MetadataList>
      {file?.scanState === 'Clean' && <HStack><Link href={contentAddress(orgId, file.id)}>{t('manualSteps.openManual')}</Link></HStack>}
      {!copiedAt && <Notice item={item} />}
      {copiedAt && (
        <Banner
          role="status" status="success" container="card"
          title={t('manualSteps.copied')} description={t('manualSteps.copiedHelp')}
          endContent={canWrite && procedureId && <Link href={editProcedureAddress(procedureId)}>{t('manualSteps.openDraft')}</Link>}
        />
      )}
      {isOpen && !canWrite && <Banner status="info" container="card" title={t('manualSteps.whoCopies')} />}
      {isOpen && !manual.isInForce && <Banner status="warning" container="card" title={problemText(t, 'manual.not_in_force')} description={t('manualSteps.askNext')} />}
      {steps.length > 0 && (
        <Section title={t('manualSteps.steps')} help={t('manualSteps.stepsHelp')}>
          {isOpen && canWrite && manual.isInForce ? <CopySteps item={item} /> : <StepList steps={steps} edition={manual.edition} />}
        </Section>
      )}
    </>
  );
}

/** What a server read in the manual of an asset. Nothing here changes a procedure by itself. */
export default function ManualSuggestionPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useManualSuggestion(id);
  return (
    <Page title={t('manualSteps.title')} actions={data && <Link href={assetFilesAddress(data.assetId)}>{t('manualSteps.backToAsset')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details item={data} />}
    </Page>
  );
}
