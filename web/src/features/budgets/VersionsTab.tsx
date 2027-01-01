import { Badge } from '@astryxdesign/core/Badge';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { useMoney } from '../purchasing/useMoney';
import {
  draftOf, editAnnualPlanAddress, newestOf, STATE_COLORS, useAnnualBudget, useAnnualChanges, useAnnualVersion, useMonthName, type AnnualAmount,
  type AnnualBudget, type AnnualVersion,
} from './annual';
import { foldedOf } from './planContent';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 140;
const REASON_WIDTH = 200;

function VersionList({ budget, address }: { budget: AnnualBudget; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { date } = useDates();
  const { money } = useMoney();
  return (
    <RecordTable<AnnualVersion & Record<string, unknown>>
      aria-label={t('annualBudgets.planTabs.versions')}
      data={budget.versions.map((version) => ({ ...version }))}
      idKey="number"
      columns={[
        {
          key: 'number', header: t('maintenance.version'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ number }) => (
            <Link href={address.linkWith({ version: number.toString() })}>{t('annualBudgets.versionNumber', { number })}</Link>
          ),
        },
        {
          key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ state }) => <Badge variant={STATE_COLORS[state]} label={t(`annualBudgets.state.${state}`)} />,
        },
        {
          key: 'planned', header: t('annualBudgets.series.planned'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ planned }) => <Text>{money(planned, budget.currency)}</Text>,
        },
        {
          key: 'createdAt', header: t('annualBudgets.dates'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ createdAt, approvedAt, replacedAt }) => (
            <VStack gap={0.5}>
              <Text type="supporting">{t('annualBudgets.writtenOn', { date: date(createdAt) })}</Text>
              {approvedAt && <Text type="supporting">{t('annualBudgets.approvedOn', { date: date(approvedAt) })}</Text>}
              {replacedAt && <Text type="supporting">{t('annualBudgets.replacedOn', { date: date(replacedAt) })}</Text>}
            </VStack>
          ),
        },
        {
          key: 'reason', header: t('approvals.reason'), width: proportional(2, { minWidth: REASON_WIDTH }),
          renderCell: ({ reason }) => <Text>{reason ?? t('annualBudgets.firstVersion')}</Text>,
        },
      ]}
    />
  );
}

/** What one version holds. An amount that is spread evenly stands in one line. */
function VersionContent({ budget, number }: { budget: AnnualBudget; number: number }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const monthName = useMonthName();
  const { data: tree } = useLocationTree();
  const { data, error } = useAnnualVersion(budget.id, number);
  const title = t('annualBudgets.contentOf', { number });
  return (
    <VStack gap={2}>
      <Heading level={2}>{title}</Heading>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <RecordTable<AnnualAmount & Record<string, unknown>>
          aria-label={title}
          data={foldedOf(data.lines).map((line) => ({ ...line, key: `${line.facilityId} ${line.kind} ${line.month}` }))}
          idKey="key"
          columns={[
            {
              key: 'facilityId', header: t('members.site'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ facilityId }) => <Text>{tree?.find(({ id }) => id === facilityId)?.name}</Text>,
            },
            {
              key: 'kind', header: t('costs.kind'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`costs.kinds.${kind}`)}</Text>,
            },
            {
              key: 'month', header: t('annualBudgets.month'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ month }) => <Text>{month ? monthName(month) : t('annualBudgets.wholeYear')}</Text>,
            },
            {
              key: 'amount', header: t('costs.amount'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ amount }) => <Text>{money(amount, data.currency)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}

function Versions({ budget, address }: { budget: AnnualBudget; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { money } = useMoney();
  const account = useSignedIn();
  const { approve } = useAnnualChanges();
  const [error, setError] = useState<unknown>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const draft = draftOf(budget);
  // The button goes with the draft that it approves.
  useFocusAfter(draft !== undefined, heading);
  const mayManage = budget.facilityIds.every((facilityId) => isAllowedIn(account, 'ManageCosts', facilityId));
  const asked = budget.versions.find(({ number }) => number.toString() === address.text('version')) ?? newestOf(budget);
  const send = async (version: AnnualVersion) => {
    setError(null);
    try {
      await approve(budget.id, { version: budget.version });
      address.change('version', version.number.toString());
    } catch (refusal) {
      setError(refusal);
      throw refusal;
    }
  };
  return (
    <VStack gap={6}>
      <VStack gap={2}>
        <Heading level={2} ref={heading} tabIndex={-1}>{t('annualBudgets.planTabs.versions')}</Heading>
        <Text color="secondary">{t('annualBudgets.versionsHelp')}</Text>
        {/* While the draft is there, its button tells the error itself. */}
        {!draft && <ProblemBanner error={error} />}
        {mayManage && (
          <HStack gap={2} wrap="wrap" vAlign="center">
            <Link href={editAnnualPlanAddress(budget.id)}>{t(draft ? 'annualBudgets.editDraft' : 'annualBudgets.newVersion')}</Link>
            {draft && (
              <ConfirmButton
                label={t('annualBudgets.approveDraft', { number: draft.number })}
                question={t('annualBudgets.approveQuestion', { number: draft.number, amount: money(draft.planned, budget.currency) })}
                subject={`${budget.id} ${budget.version}`}
                onConfirm={() => send(draft)}
                isRepeatable
              />
            )}
          </HStack>
        )}
        <VersionList budget={budget} address={address} />
      </VStack>
      {asked && <VersionContent budget={budget} number={asked.number} />}
    </VStack>
  );
}

/** Every version of the plan with its reason. The draft can be changed and approved. */
export function VersionsTab({ id, address }: { id: string; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const { data, error } = useAnnualBudget(id);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Versions budget={data} address={address} />}
    </>
  );
}
