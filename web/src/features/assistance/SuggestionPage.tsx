import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useOrgId } from '../assets/assets';
import { contentAddress, thumbnailAddress } from '../files/files';
import { FINDINGS_ADDRESS } from '../findings/findings';
import { AssetChoice } from './AssetChoice';
import { SuggestedFault } from './SuggestedFault';
import { SuggestedFields } from './SuggestedFields';
import { SuggestionDecision, SuggestionQuestion } from './SuggestionDecision';
import { SuggestionPreview } from './SuggestionPreview';
import { STATE_TONES, suggestionAddress, SUGGESTIONS_ADDRESS, useSuggestion, type SuggestionItem } from './suggestions';

const PICTURE_SIZE = 160;

/** Says that a machine wrote this, or why it did not. The words stand beside the color. */
function DraftNotice({ draft }: Pick<SuggestionItem, 'draft'>) {
  const { t } = useTranslation();
  if (draft === 'Waiting') {
    return <HStack><Spinner label={t('suggestions.notices.Waiting')} /></HStack>;
  }

  return (
    <Banner
      role="status" status={draft === 'Failed' ? 'warning' : 'info'} container="card"
      title={t(`suggestions.notices.${draft}`)} description={t(draft === 'Done' ? 'suggestions.checkFirst' : 'suggestions.fillByHand')}
    />
  );
}

/** What the draft was made from. It stays as it was, also when the original changes. */
function Source({ item: { source, facilityName, createdAt } }: { item: SuggestionItem }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { dateTime } = useDates();
  const { kind, id, text, version } = source;
  return (
    <SettingsGroup title={t('suggestions.source')}>
      <VStack gap={3}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('suggestions.kind')}>{t(`suggestions.kinds.${kind}`)}</MetadataListItem>
          <MetadataListItem label={t('suggestions.version')}>{String(version)}</MetadataListItem>
          <MetadataListItem label={t('members.site')}>{facilityName}</MetadataListItem>
          <MetadataListItem label={t('workOrders.enteredAt')}>{dateTime(createdAt)}</MetadataListItem>
        </MetadataList>
        {text && <Text style={{ whiteSpace: 'pre-wrap' }}>{text}</Text>}
        {kind === 'Picture' && id && (
          <VStack gap={1}>
            <img src={thumbnailAddress(orgId, id)} alt="" width={PICTURE_SIZE} height={PICTURE_SIZE} style={{ objectFit: 'cover' }} />
            <Link href={contentAddress(orgId, id)}>{t('suggestions.openPicture')}</Link>
          </VStack>
        )}
        {kind === 'Finding' && id && <Link href={`${FINDINGS_ADDRESS}/${id}`}>{t('suggestions.openFinding')}</Link>}
      </VStack>
    </SettingsGroup>
  );
}

function Details({ item }: { item: SuggestionItem }) {
  const { t } = useTranslation();
  const isOpen = item.state === 'Open';
  return (
    <>
      <HStack><Badge variant={STATE_TONES[item.state]} label={t(`suggestions.states.${item.state}`)} /></HStack>
      {isOpen && !item.source.isCurrent && (
        <Banner
          role="status" status="warning" container="card" title={t('suggestions.sourceChanged')} description={t('suggestions.sourceChangedHelp')}
        />
      )}
      <SuggestionDecision decision={item.decision} />
      <DraftNotice draft={item.draft} />
      <Source item={item} />
      {isOpen && item.assets.length > 0 && <AssetChoice item={item} />}
      <SettingsGroup title={t('suggestions.work')} help={t('suggestions.workHelp')}><SuggestedFields fields={item.fields} facilityId={item.facilityId} /></SettingsGroup>
      <SuggestedFault item={item} />
      {isOpen && <SuggestionPreview item={item} />}
      {isOpen && <SuggestionQuestion item={item} />}
    </>
  );
}

/** One suggestion: where every word comes from, and what would become of it. */
export default function SuggestionPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useSuggestion(id);
  const title = data?.fields.find(({ name }) => name === 'title')?.value
    ?? (data ? t('suggestions.untitled', { kind: t(`suggestions.kinds.${data.source.kind}`) }) : t('suggestions.suggestion'));
  return (
    <Page
      title={title}
      actions={(
        <>
          {data?.state === 'Open' && <Link href={`${suggestionAddress(id)}/edit`}>{t('suggestions.correct')}</Link>}
          <Link href={SUGGESTIONS_ADDRESS}>{t('suggestions.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details item={data} />}
    </Page>
  );
}
