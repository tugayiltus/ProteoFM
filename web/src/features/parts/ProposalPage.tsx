import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { canSeeRequests, requestsOfPartAddress } from '../purchasing/purchasing';
import { PartName } from './PartName';
import { StockDialog } from './StockFields';
import { PROPOSALS_ADDRESS, useProposal, useStockChanges, warehouseAddress, type ProposalItem } from './parts';
import { useAmounts } from './useAmounts';

function DismissDialog({ proposal, onClose }: { proposal: ProposalItem; onClose: () => void }) {
  const { t } = useTranslation();
  const { dismiss } = useStockChanges();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await dismiss(proposal.id, { version: proposal.version, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <StockDialog title={t('proposals.dismiss')} subtitle={t('proposals.dismissHelp')} saveLabel={t('proposals.dismiss')} form={form} onClose={onClose}>
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </StockDialog>
  );
}

/** One proposed order with the figures behind it. A person decides, never the server. */
export default function ProposalPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { dateTime } = useDates();
  const { amount } = useAmounts();
  const { data, error } = useProposal(id);
  const { accept } = useStockChanges();
  const account = useSignedIn();
  const [isDismissing, setIsDismissing] = useState(false);
  const acceptance = useMutation({ mutationFn: ({ version }: ProposalItem) => accept(id, { version }) });
  useFocusAfter(isDismissing || acceptance.isPending);
  return (
    <Page title={t('proposals.one')} actions={<Link href={PROPOSALS_ADDRESS}>{t('proposals.all')}</Link>}>
      <ProblemBanner error={error ?? acceptance.error} />
      <Unconfirmed error={acceptance.error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <HStack>
            <Badge variant={data.state === 'Open' ? 'warning' : 'neutral'} label={t(`proposals.states.${data.state}`)} />
          </HStack>
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('parts.part')}><PartName id={data.partId} sku={data.sku} name={data.partName} /></MetadataListItem>
            <MetadataListItem label={t('warehouses.warehouse')}>
              <Link href={warehouseAddress(data.warehouseId)}>{data.warehouseName}</Link>
            </MetadataListItem>
            <MetadataListItem label={t('proposals.quantity')}>{amount(data.quantity, data.unit)}</MetadataListItem>
            <MetadataListItem label={t('stock.onHand')}>{amount(data.onHand, data.unit)}</MetadataListItem>
            <MetadataListItem label={t('stock.reserved')}>{amount(data.reserved, data.unit)}</MetadataListItem>
            <MetadataListItem label={t('proposals.openOrders')}>{amount(data.openOrders, data.unit)}</MetadataListItem>
            <MetadataListItem label={t('proposals.target')}>{amount(data.target, data.unit)}</MetadataListItem>
            <MetadataListItem label={t('proposals.createdAt')}>{dateTime(data.createdAt)}</MetadataListItem>
            {data.decidedAt && <MetadataListItem label={t('requests.decidedAt')}>{dateTime(data.decidedAt)}</MetadataListItem>}
            {data.decidedBy && <MetadataListItem label={t('proposals.decidedBy')}>{data.decidedBy}</MetadataListItem>}
            {data.reason && <MetadataListItem label={t('approvals.reason')}>{data.reason}</MetadataListItem>}
          </MetadataList>
          {data.state === 'Open' && <Text color="secondary">{t('proposals.acceptHelp')}</Text>}
          {data.state === 'Accepted' && canSeeRequests(account) && (
            <HStack><Link href={requestsOfPartAddress(data.partId)}>{t('proposals.request')}</Link></HStack>
          )}
          {data.state === 'Open' && data.mayDecide && (
            <HStack gap={2} wrap="wrap">
              <Button label={t('proposals.accept')} variant="primary" isLoading={acceptance.isPending} onClick={() => acceptance.mutate(data)} />
              <Button label={t('proposals.dismiss')} isDisabled={acceptance.isPending} onClick={() => setIsDismissing(true)} />
            </HStack>
          )}
          {isDismissing && <DismissDialog proposal={data} onClose={() => setIsDismissing(false)} />}
        </>
      )}
    </Page>
  );
}
