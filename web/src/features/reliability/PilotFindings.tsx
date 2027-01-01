import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAmounts as useUnitAmounts } from '../meters/useAmounts';
import { useAmounts } from '../reports/useAmounts';
import { ConfidenceBadge } from './ConfidenceBadge';
import type { Pilot, PilotResult, PilotScore } from './pilots';

type Shortage = PilotResult['shortages'][number];

const NAME_WIDTH = 200;
const NUMBER_WIDTH = 120;

/** Without enough data there is no figure at all, only what was missing. */
function Shortages({ shortages }: { shortages: readonly Shortage[] }) {
  const { t } = useTranslation();
  const { count, share } = useAmounts();
  const write = (need: Shortage['need'], value: number) => (need === 'Coverage' ? share(value) : count(value));
  return (
    <>
      <Banner status="warning" container="card" title={t('pilots.noResult')} />
      <Table<Shortage & Record<string, unknown>>
        aria-label={t('pilots.shortages')}
        idKey="need"
        data={[...shortages]}
        columns={[
          {
            key: 'need', header: t('pilots.need'), width: proportional(2, { minWidth: NAME_WIDTH }),
            renderCell: ({ need }) => <Text>{t(`pilots.needs.${need}`)}</Text>,
          },
          {
            key: 'found', header: t('pilots.found'), align: 'end', width: proportional(1, { minWidth: NUMBER_WIDTH }),
            renderCell: ({ need, found }) => <Text>{write(need, found)}</Text>,
          },
          {
            key: 'needed', header: t('pilots.needed'), align: 'end', width: proportional(1, { minWidth: NUMBER_WIDTH }),
            renderCell: ({ need, needed }) => <Text>{write(need, needed)}</Text>,
          },
        ]}
      />
    </>
  );
}

/** The figures of the method, and beside them those of the limit alarm to compare. */
function Scores({ result: { testFailures, model, limit } }: { result: PilotResult }) {
  const { t } = useTranslation();
  const { count, hours } = useAmounts();
  const lead = (value: number | null | undefined) => (value === null || value === undefined ? t('pilots.noLead') : hours(value));
  const figures: [id: string, name: string, write: (score: PilotScore) => string][] = [
    ['testFailures', t('pilots.needs.TestFailures'), () => count(testFailures)],
    ['falseAlarms', t('pilots.falseAlarms'), ({ falseAlarms }) => count(falseAlarms)],
    ['falsePer30', t('pilots.falsePer30'), ({ falseAlarmsPer30Days }) => count(falseAlarmsPer30Days)],
    ['missed', t('pilots.missed'), ({ missed }) => count(missed)],
    ['found', t('pilots.foundFailures'), ({ found }) => count(found)],
    ['unseen', t('pilots.unseen'), ({ unseen }) => count(unseen)],
    ['undecided', t('pilots.undecided'), ({ undecided }) => count(undecided)],
    ['shortestLead', t('pilots.shortestLead'), ({ shortestLeadHours }) => lead(shortestLeadHours)],
    ['medianLead', t('pilots.medianLead'), ({ medianLeadHours }) => lead(medianLeadHours)],
    ['evaluated', t('pilots.evaluated'), ({ evaluatedHours }) => hours(evaluatedHours)],
  ];
  const rows = figures.map(([id, name, write]) => ({ id, name, model: model ? write(model) : '', limit: limit ? write(limit) : '' }));
  return (
    <Table<(typeof rows)[number] & Record<string, unknown>>
      aria-label={t('pilots.scores')}
      idKey="id"
      data={rows}
      columns={[
        { key: 'name', header: t('pilots.figure'), width: proportional(2, { minWidth: NAME_WIDTH }) },
        ...(model ? [{ key: 'model', header: t('pilots.model'), align: 'end' as const, width: proportional(1, { minWidth: NUMBER_WIDTH }) }] : []),
        ...(limit ? [{ key: 'limit', header: t('pilots.limit'), align: 'end' as const, width: proportional(1, { minWidth: NUMBER_WIDTH }) }] : []),
      ]}
    />
  );
}

/** The usual value of the sensor, its value before failures, and the line between the two. */
function Learned({ result: { learningFailures, normalPeriods }, pattern, unit }: {
  result: PilotResult; pattern: NonNullable<PilotResult['pattern']>; unit: string;
}) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const amount = useUnitAmounts();
  return (
    <VStack gap={3}>
      <Heading level={3}>{t('pilots.learned')}</Heading>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('pilots.needs.LearningFailures')}>{count(learningFailures)}</MetadataListItem>
        <MetadataListItem label={t('pilots.needs.NormalPeriods')}>{count(normalPeriods)}</MetadataListItem>
        <MetadataListItem label={t('pilots.normalMean')}>{amount(pattern.normalMean, unit)}</MetadataListItem>
        <MetadataListItem label={t('pilots.normalDeviation')}>{amount(pattern.normalDeviation, unit)}</MetadataListItem>
        <MetadataListItem label={t('pilots.beforeFailure')}>{amount(pattern.beforeFailureMean, unit)}</MetadataListItem>
        <MetadataListItem label={t('pilots.warningLine')}>{amount(pattern.warningLine, unit)}</MetadataListItem>
      </MetadataList>
    </VStack>
  );
}

function Result({ result, unit }: { result: PilotResult; unit: string }) {
  const { t } = useTranslation();
  const { confidence, model, modelReason, limit, limitReason, pattern } = result;
  return (
    <>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('risks.confidence')}><ConfidenceBadge confidence={confidence} /></MetadataListItem>
      </MetadataList>
      <Text>{t('pilots.scoresHelp')}</Text>
      {!model && modelReason && <Banner status="info" container="card" title={t(`pilots.reasons.${modelReason}`)} />}
      {!limit && limitReason && <Text>{t(`pilots.reasons.${limitReason}`)}</Text>}
      {(model ?? limit) && <Scores result={result} />}
      {pattern && <Learned result={result} pattern={pattern} unit={unit} />}
    </>
  );
}

/** What came out of a run. A run with too little data shows no figure in the place of a result. */
export function PilotFindings({ pilot: { channel, result } }: { pilot: Pilot }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Heading level={2}>{t('pilots.findings')}</Heading>
      {result.shortages.length > 0 ? <Shortages shortages={result.shortages} /> : <Result result={result} unit={channel.unit} />}
    </VStack>
  );
}
