import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { useMoney } from '../purchasing/useMoney';
import { workOrderAddress } from '../workOrders/workOrders';
import { isRepeatable, LEDGER_TONES, type LedgerItem } from './ledger';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const STATE_WIDTH = 260;
const TEXT_WIDTH = 180;
const AMOUNT_WIDTH = 140;

/** What the ledger said, and what a person does next when it did not take the line. */
function Answer({ line: { state, problem, acceptanceNumber, correctsId, correctsNumber, nextTryAt } }: { line: LedgerItem }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  return (
    <VStack gap={1}>
      <HStack><Badge variant={LEDGER_TONES[state]} label={t(`ledger.states.${state}`)} /></HStack>
      {acceptanceNumber !== null && <Text>{t('ledger.acceptance', { number: acceptanceNumber })}</Text>}
      {correctsId !== null && (
        <Text color="secondary">{correctsNumber === null ? t('ledger.correctsWaiting') : t('ledger.corrects', { number: correctsNumber })}</Text>
      )}
      {problem !== null && <Text>{t(`ledger.problems.${problem}`)}</Text>}
      {problem === 'NoAnswer' && <Text>{nextTryAt === null ? t('ledger.ended') : t('ledger.next', { time: dateTime(nextTryAt) })}</Text>}
    </VStack>
  );
}

/** The work of the line. Without the right to open it, it stays a plain number. */
function Work({ line: { workOrderId, workOrderNumber, facilityId } }: { line: LedgerItem }) {
  const account = useSignedIn();
  const { data: tree } = useLocationTree();
  return (
    <VStack gap={1}>
      {isAllowedIn(account, 'ViewWorkOrders', facilityId)
        ? <Link href={workOrderAddress(workOrderId)}>{workOrderNumber}</Link>
        : <Text>{workOrderNumber}</Text>}
      <Text color="secondary">{tree?.find(({ id }) => id === facilityId)?.name}</Text>
    </VStack>
  );
}

/** The lines on their way to the ledger, each with its own answer and its own button. */
export function LedgerTable({ lines, sending, onRepeat }: {
  lines: readonly LedgerItem[];
  /** The line that is being sent again. */
  sending: string | null;
  onRepeat: (line: LedgerItem) => void;
}) {
  const { t, i18n } = useTranslation();
  const account = useSignedIn();
  const { day } = useDates();
  const { money } = useMoney();
  const canRepeat = (line: LedgerItem) => isRepeatable(line) && isAllowedIn(account, 'ManageCosts', line.facilityId);
  const unitOf = (unit: LedgerItem['unit']) => (unit === 'Minute' || unit === 'Service' ? t(`ledger.units.${unit}`) : t(`parts.unitShort.${unit}`));
  return (
    <RecordTable<LedgerItem & Record<string, unknown>>
      aria-label={t('ledger.title')}
      data={[...lines]}
      idKey="id"
      columns={[
        {
          key: 'kind',
          header: t('costs.line'),
          width: proportional(1, { minWidth: TEXT_WIDTH }),
          renderCell: ({ kind, bookedOn, partName }) => (
            <VStack gap={1}>
              <Text>{t(`ledger.kinds.${kind}`)}</Text>
              {partName !== null && <Text>{partName}</Text>}
              <Text color="secondary">{day(bookedOn)}</Text>
            </VStack>
          ),
        },
        { key: 'work', header: t('ledger.work'), width: proportional(1, { minWidth: TEXT_WIDTH }), renderCell: (line) => <Work line={line} /> },
        {
          key: 'quantity',
          header: t('ledger.quantity'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ quantity, unit }) => <Text>{`${new Intl.NumberFormat(i18n.language).format(quantity)} ${unitOf(unit)}`}</Text>,
        },
        {
          key: 'amount',
          header: t('costs.amount'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ amount, currency }) => <Text>{money(amount, currency)}</Text>,
        },
        {
          key: 'costCentre',
          header: t('ledger.costCentre'),
          width: proportional(1, { minWidth: AMOUNT_WIDTH }),
          renderCell: ({ costCentre }) => <Text color={costCentre === null ? 'secondary' : 'primary'}>{costCentre ?? t('ledger.noCostCentre')}</Text>,
        },
        {
          key: 'state',
          header: t('ledger.answer'),
          width: proportional(2, { minWidth: STATE_WIDTH }),
          renderCell: (line) => <Answer line={line} />,
        },
        ...(lines.some(canRepeat) ? [{
          key: 'actions',
          header: t('members.actions'),
          width: proportional(1, { minWidth: TEXT_WIDTH }),
          renderCell: (line: LedgerItem) => canRepeat(line) && (
            <Button
              size="sm"
              label={t('ledger.again', { amount: money(line.amount, line.currency), number: line.workOrderNumber })}
              isLoading={sending === line.id}
              isDisabled={sending !== null && sending !== line.id}
              onClick={() => onRepeat(line)}
            >
              {t('rowActions.sendAgain')}
            </Button>
          ),
        }] : []),
      ]}
    />
  );
}
