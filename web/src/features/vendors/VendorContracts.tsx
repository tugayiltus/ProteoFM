import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { NumberField } from '../parts/StockFields';
import { refused, useNumbers } from '../parts/useNumbers';
import { readDuration, writeDuration } from '../sla/policies';
import { VendorDialog } from './VendorDialog';
import {
  endState, todayIn, useRefreshVendors, useVendorChanges, useVendorContracts, type VendorContractItem, type VendorDetails,
} from './vendors';

const NAME_WIDTH = 170;
const TEXT_WIDTH = 140;
const STATE_WIDTH = 160;
const ACTIONS_WIDTH = 90;
const USUAL_NOTICE = 30;

type Row = VendorContractItem & Record<string, unknown>;

/** How long the contract runs, and how fast the vendor has to be. */
function ContractDialog({ vendorId, edited, onClose }: { vendorId: string; edited: VendorContractItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const { addContract, changeContract } = useVendorChanges();
  const form = useForm({
    initial: {
      name: edited?.name ?? '',
      number: edited?.number ?? '',
      startsOn: edited?.startsOn ?? '',
      endsOn: edited?.endsOn ?? '',
      responseMinutes: writeDuration(edited?.responseMinutes ?? null),
      serviceMinutes: writeDuration(edited?.serviceMinutes ?? null),
      noticeDays: (edited?.noticeDays ?? USUAL_NOTICE).toString(),
    },
    required: ['name', 'startsOn', 'endsOn', 'noticeDays'],
    submit: async (texts) => {
      numbers.check(['noticeDays']);
      numbers.check(['startsOn', 'endsOn'], 'invalid');
      const responseMinutes = readDuration(texts.responseMinutes);
      const serviceMinutes = readDuration(texts.serviceMinutes);
      if (responseMinutes === undefined || serviceMinutes === undefined) {
        throw refused({
          ...(responseMinutes === undefined && { responseMinutes: ['sla_policy.wrong_duration'] }),
          ...(serviceMinutes === undefined && { serviceMinutes: ['sla_policy.wrong_duration'] }),
        });
      }

      const values = {
        name: texts.name.trim(),
        number: texts.number.trim() || null,
        startsOn: texts.startsOn,
        endsOn: texts.endsOn,
        responseMinutes,
        serviceMinutes,
        noticeDays: Number(texts.noticeDays),
      };
      await (edited ? changeContract(vendorId, edited.id, { values, version: edited.version }) : addContract(vendorId, values));
      onClose();
    },
  });
  return (
    <VendorDialog title={t(edited ? 'vendors.changeContract' : 'vendors.addContract')} form={form} refresh={useRefreshVendors()} onClose={onClose}>
      <TextInput {...form.field('name')} label={t('locations.name')} />
      <TextInput {...form.field('number')} label={t('vendors.contractNumber')} />
      <DayInput label={t('vendors.startsOn')} input={form.field('startsOn')} onEntryErrorChange={numbers.watch('startsOn')} />
      <DayInput label={t('vendors.endsOn')} input={form.field('endsOn')} onEntryErrorChange={numbers.watch('endsOn')} />
      <TextInput {...form.field('responseMinutes')} label={t('vendors.responseTarget')} description={t('vendors.targetHelp')} />
      <TextInput {...form.field('serviceMinutes')} label={t('vendors.serviceTarget')} description={t('vendors.targetHelp')} />
      <NumberField
        label={t('vendors.noticeDays')}
        description={t('vendors.contractNoticeHelp')}
        field={form.field('noticeDays')}
        numbers={numbers}
        units={t('join.days')}
        isInteger
      />
    </VendorDialog>
  );
}

function EndDialog({ vendorId, contract, onClose }: { vendorId: string; contract: VendorContractItem; onClose: () => void }) {
  const { t } = useTranslation();
  const { endContract } = useVendorChanges();
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await endContract(vendorId, contract.id, { reason: reason.trim(), version: contract.version });
      onClose();
    },
  });
  return (
    <VendorDialog
      title={t('vendors.endContract')}
      subtitle={contract.name}
      saveLabel={t('vendors.endContract')}
      isDestructive
      form={form}
      refresh={useRefreshVendors()}
      onClose={onClose}
    >
      <Text>{t('vendors.endContractHelp')}</Text>
      <TextArea {...form.field('reason')} label={t('approvals.reason')} />
    </VendorDialog>
  );
}

/** Whether the contract holds, and the warning before its end. The ends of the papers are warned about apart from it. */
function ContractState({ contract: { startsOn, endsOn, noticeDays, endedAt, endReason } }: { contract: VendorContractItem }) {
  const { t } = useTranslation();
  const { date, timeZone } = useDates();
  const today = todayIn(timeZone);
  if (endedAt !== null) {
    return (
      <VStack gap={1}>
        <HStack><Badge label={t('vendors.endedEarly')} /></HStack>
        <Text>{`${date(endedAt)}: ${endReason ?? ''}`}</Text>
      </VStack>
    );
  }

  if (startsOn > today) {
    return <Badge variant="info" label={t('vendors.startsLater')} />;
  }

  const state = endState(endsOn, noticeDays, today);
  return <Badge variant={({ over: 'error', soon: 'warning', fine: 'success' } as const)[state]} label={t(`vendors.contractStates.${state}`)} />;
}

/** The contracts of a vendor with their targets. */
export function VendorContracts({ vendor: { id, canEdit } }: { vendor: VendorDetails }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { data, error } = useVendorContracts(id);
  const [open, setOpen] = useState<{ what: 'change' | 'end'; contract: VendorContractItem } | 'add' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const column = (key: string, header: string, text: (contract: Row) => string) => ({
    key, header, width: proportional(1, { minWidth: TEXT_WIDTH }), renderCell: (contract: Row) => <Text>{text(contract)}</Text>,
  });
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('vendors.noContracts')} headingLevel={2} />}
      {data && data.length > 0 && (
        <RecordTable<Row>
          aria-label={t('vendors.tabs.contracts')}
          data={data}
          idKey="id"
          columns={[
            {
              key: 'name',
              header: t('vendors.contract'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ name, number }) => (
                <VStack gap={0}>
                  <Text>{name}</Text>
                  {number && <Text color="secondary">{number}</Text>}
                </VStack>
              ),
            },
            {
              key: 'state',
              header: t('locations.state'),
              width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: (contract) => <ContractState contract={contract} />,
            },
            column('startsOn', t('vendors.startsOn'), ({ startsOn }) => day(startsOn)),
            column('endsOn', t('vendors.endsOn'), ({ endsOn }) => day(endsOn)),
            column('responseMinutes', t('vendors.responseTarget'), ({ responseMinutes }) => writeDuration(responseMinutes) || '–'),
            column('serviceMinutes', t('vendors.serviceTarget'), ({ serviceMinutes }) => writeDuration(serviceMinutes) || '–'),
            ...(canEdit ? [{
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (contract: Row) => (contract.endedAt === null && (
                <MoreMenu
                  label={t('people.actionsFor', { name: contract.name })}
                  items={[
                    { label: t('vendors.changeContract'), onClick: () => setOpen({ what: 'change', contract }) },
                    { label: t('vendors.endContract'), onClick: () => setOpen({ what: 'end', contract }) },
                  ]}
                />
              )),
            }] : []),
          ]}
        />
      )}
      {canEdit && <HStack><Button label={t('vendors.addContract')} onClick={() => setOpen('add')} /></HStack>}
      {open === 'add' && <ContractDialog vendorId={id} edited={null} onClose={close} />}
      {open !== null && open !== 'add' && open.what === 'change' && <ContractDialog vendorId={id} edited={open.contract} onClose={close} />}
      {open !== null && open !== 'add' && open.what === 'end' && <EndDialog vendorId={id} contract={open.contract} onClose={close} />}
    </VStack>
  );
}
