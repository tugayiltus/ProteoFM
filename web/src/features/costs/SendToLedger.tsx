import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { RecordDialog } from '../integrations/RecordDialog';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { ledgerOfWork, useLedgerConnections, useSendToLedger, type LedgerConnection, type LedgerSending } from './ledger';

/** What the server did. Nothing is known about it when only the answer to an earlier try was lost. */
type Outcome = LedgerSending | 'replayed';

/** What was sent now, and what stays here and why. */
function Result({ outcome }: { outcome: Outcome }) {
  const { t } = useTranslation();
  if (outcome === 'replayed') {
    return <Done text={t('ledger.send.replayed')} />;
  }

  const { added, otherCosts, isWithoutLabour } = outcome;
  return (
    <>
      {added > 0 ? <Done text={t('ledger.send.added', { count: added })} /> : <Text>{t('ledger.send.nothing')}</Text>}
      {otherCosts > 0 && <Text>{t('ledger.send.others', { count: otherCosts })}</Text>}
      {isWithoutLabour && <Text>{t('ledger.send.withoutLabour')}</Text>}
    </>
  );
}

/** The form comes with the connections, so that the only one is already chosen. */
function SendForm({ workOrder, connections, onSent }: {
  workOrder: WorkOrderDetails; connections: LedgerConnection[]; onSent: (outcome: Outcome) => void;
}) {
  const { t } = useTranslation();
  const send = useSendToLedger();
  const form = useForm({
    initial: { connectorId: connections.length === 1 ? connections[0]?.id ?? '' : '' },
    required: ['connectorId'],
    submit: async ({ connectorId }) => onSent(await send({ connectorId, workOrderNumber: workOrder.number }) ?? 'replayed'),
  });
  return (
    <VStack gap={4}>
      <ProblemBanner error={form.error} />
      <Unconfirmed error={form.error} />
      <Text color="secondary">{t('ledger.send.help')}</Text>
      <form {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('connectorId')}
            label={t('ledger.send.connection')}
            placeholder={t('common.choose')}
            options={connections.map(({ id, name, sourceSystem }) => ({ value: id, label: `${name} · ${sourceSystem}` }))}
          />
          <HStack><Button type="submit" variant="primary" label={t('ledger.send.now')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </VStack>
  );
}

/** Sends the costs of one work order. What the ledger already has is not sent again. */
function SendDialog({ workOrder, onClose }: { workOrder: WorkOrderDetails; onClose: () => void }) {
  const { t } = useTranslation();
  const { data, error } = useLedgerConnections();
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const connections = data?.items.filter(({ facilityIds }) => facilityIds.includes(workOrder.facilityId)) ?? [];
  const resultRef = useRef<HTMLElement>(null);
  // The form goes away with its button.
  useFocusAfter(outcome === null, resultRef);
  return (
    <RecordDialog title={t('ledger.send.title')} subtitle={workOrder.number} error={error} isLoading={!data && !error} onClose={onClose}>
      {data && !data.isReady && <Text>{t('problem.ledger_no_adapter')}</Text>}
      {data?.isReady && connections.length === 0 && <Text>{t('ledger.send.noConnection')}</Text>}
      {data?.isReady && connections.length > 0 && !outcome && <SendForm workOrder={workOrder} connections={connections} onSent={setOutcome} />}
      {outcome && (
        <VStack ref={resultRef} tabIndex={-1} gap={3}>
          <Result outcome={outcome} />
          <HStack><Link href={ledgerOfWork(workOrder.id)}>{t('ledger.ofWork')}</Link></HStack>
        </VStack>
      )}
    </RecordDialog>
  );
}

/** The person chooses the work and the moment. Nothing goes to a ledger by itself. */
export function SendToLedger({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  useFocusAfter(isOpen);
  return (
    <>
      <HStack><Button label={t('ledger.send.title')} onClick={() => setIsOpen(true)} /></HStack>
      {isOpen && <SendDialog workOrder={workOrder} onClose={() => setIsOpen(false)} />}
    </>
  );
}
