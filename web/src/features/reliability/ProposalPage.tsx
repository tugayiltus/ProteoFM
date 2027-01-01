import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { useTitleAfter } from '../../shell/useTitleAfter';
import { assetAddress } from '../assets/assets';
import { newestRevision, planAddress, usePlan } from '../maintenance/maintenance';
import { useAmounts } from '../reports/useAmounts';
import { Comparison } from './Comparison';
import { ConfidenceBadge } from './ConfidenceBadge';
import { DecisionDialog, type Decision } from './DecisionDialog';
import { ProposalBadge } from './ProposalBadge';
import { PROPOSALS_ADDRESS, useProposal, type Proposal } from './proposals';
import { useMethodName } from './useMethodName';

/** The decision of a person, or the buttons for it. Each change of the plan makes an open proposal impossible to accept, so the page says that first. */
function Deciding({ proposal }: { proposal: Proposal }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { asset, planId, planVersion, state, decisionReason, decidedBy, decidedAt } = proposal;
  const isOpen = state === 'Open';
  // The page works without the plan. The server checks it again in any case.
  const { data: plan } = usePlan(planId);
  const [decision, setDecision] = useState<Decision | null>(null);
  const thenTitle = useTitleAfter(!isOpen);
  const hasDraft = Boolean(plan?.draft);
  const isChanged = plan !== undefined && plan.version !== planVersion;
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('locations.state')}</Heading>
      <HStack><ProposalBadge state={state} /></HStack>
      {isOpen && (hasDraft || isChanged) && <Banner status="warning" container="card" title={t(hasDraft ? 'intervals.draftOpen' : 'intervals.planChanged')} />}
      {isOpen && <Text color="secondary">{t('intervals.onlyThen')}</Text>}
      {isOpen && !asset.isSample && (
        <HStack gap={3} wrap="wrap">
          {!hasDraft && !isChanged && <Button variant="primary" label={t('intervals.accept')} onClick={() => setDecision('accept')} />}
          <Button label={t('intervals.reject')} onClick={() => setDecision('reject')} />
        </HStack>
      )}
      {!isOpen && (
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('intervals.decidedBy')}>{decidedBy ?? t('reliability.formerMember')}</MetadataListItem>
          <MetadataListItem label={t('intervals.decidedAt')}>{decidedAt ? dateTime(decidedAt) : '–'}</MetadataListItem>
          <MetadataListItem label={t('intervals.reason')}>{decisionReason ?? '–'}</MetadataListItem>
        </MetadataList>
      )}
      {decision && (
        <DecisionDialog
          key={decision}
          proposal={proposal}
          assetName={sampleName(t, asset)}
          decision={decision}
          thenTitle={thenTitle}
          onClose={() => setDecision(null)}
        />
      )}
    </VStack>
  );
}

function Details({ proposal }: { proposal: Proposal }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { count } = useAmounts();
  const methodName = useMethodName();
  const { asset, planId, method, methodVersion, confidence, reason, from, until, failures, createdAt } = proposal;
  const { data: plan } = usePlan(planId);
  const title = plan && newestRevision(plan)?.terms.title;
  return (
    <VStack gap={6}>
      <Comparison proposal={proposal} />
      <Deciding proposal={proposal} />
      <VStack gap={3}>
        <Heading level={3} accessibilityLevel={2}>{t('intervals.rests')}</Heading>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('assets.asset')}><Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link></MetadataListItem>
          <MetadataListItem label={t('intervals.plan')}><Link href={planAddress(planId)}>{title ?? t('intervals.plan')}</Link></MetadataListItem>
          <MetadataListItem label={t('risks.confidence')}>
            <VStack gap={1}>
              <ConfidenceBadge confidence={confidence} />
              <Text type="supporting" color="secondary">{t(`risks.reason${reason}`)}</Text>
            </VStack>
          </MetadataListItem>
          <MetadataListItem label={t('intervals.looked')}>{t('intervals.span', { from: dateTime(from), to: dateTime(until) })}</MetadataListItem>
          <MetadataListItem label={t('intervals.failures')}>{count(failures)}</MetadataListItem>
          <MetadataListItem label={t('risks.method')}>{methodName(method, methodVersion)}</MetadataListItem>
          <MetadataListItem label={t('intervals.createdAt')}>{dateTime(createdAt)}</MetadataListItem>
        </MetadataList>
      </VStack>
    </VStack>
  );
}

/** One proposal for another interval: the present plan beside the proposed one, what it rests on, and the decision. */
export default function ProposalPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useProposal(id);
  return (
    <Page
      title={data ? t('intervals.titleOf', { asset: sampleName(t, data.asset) }) : t('intervals.one')}
      actions={<Link href={PROPOSALS_ADDRESS}>{t('intervals.all')}</Link>}
    >
      <Text color="secondary">{t('intervals.help')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details key={id} proposal={data} />}
    </Page>
  );
}
