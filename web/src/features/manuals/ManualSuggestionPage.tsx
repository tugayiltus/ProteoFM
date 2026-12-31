import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { assetAddress, useOrgId } from '../assets/assets';
import { contentAddress } from '../files/files';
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
  const { assetId, assetCode, assetName, manual, steps } = item;
  const { file } = manual;
  return (
    <>
      <MetadataList>
        <MetadataListItem label={t('requests.asset')}><Link href={assetAddress(assetId)}>{`${assetCode} ${assetName}`}</Link></MetadataListItem>
        <MetadataListItem label={t('manuals.one')}><Link href={manualAddress(manual.id)}>{manualLabel(manual)}</Link></MetadataListItem>
        <MetadataListItem label={t('locations.state')}><ManualBadge manual={manual} /></MetadataListItem>
      </MetadataList>
      {file?.scanState === 'Clean' && <HStack><Link href={contentAddress(orgId, file.id)}>{t('manualSteps.openManual')}</Link></HStack>}
      <Notice item={item} />
      {steps.length > 0 && (
        <Section title={t('manualSteps.steps')} help={t('manualSteps.stepsHelp')}><StepList steps={steps} edition={manual.edition} /></Section>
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
