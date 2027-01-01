import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { assetAddress } from '../assets/assets';
import { procedureAddress, procedureLabel } from '../procedures/procedures';
import { ProposeInterval } from '../reliability/ProposeInterval';
import { typeName } from '../workCatalog/workCatalog';
import { timeOf } from '../workOrders/repetition';
import { ArchivedProcedure } from './ArchivedProcedure';
import { PeriodTable } from './PeriodTable';
import { PlanSteps } from './PlanSteps';
import { addDays } from './days';
import { Interval, Maintainer, PlanBadge } from './labels';
import {
  editPlanAddress, newestRevision, PLANS_ADDRESS, todayIn, usePeriods, usePlan, type PlanDetails, type PlanRevision,
} from './maintenance';

/** The narrowest column, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 140;
/** The page shows the periods of the last quarter, so that late ones are seen, and of the nine months to come. */
const DAYS_BACK = 90;
const DAYS_AHEAD = 270;

function Terms({ title, revision }: { title: string; revision: PlanRevision }) {
  const { t, i18n } = useTranslation();
  const { day } = useDates();
  const { terms, category, workType, maintainer, procedure } = revision;
  const month = new Intl.DateTimeFormat(i18n.language, { month: 'long', timeZone: 'UTC' });
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{title}</Heading>
      <Text>{terms.description}</Text>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('requests.subject')}>{terms.title}</MetadataListItem>
        <MetadataListItem label={t('approvals.workType')}>{typeName(t, workType)}</MetadataListItem>
        <MetadataListItem label={t('categories.category')}>{category.name}</MetadataListItem>
        <MetadataListItem label={t('requestCategories.priority')}>{t(`priority.${terms.priority}`)}</MetadataListItem>
        <MetadataListItem label={t('workProcedure.title')}>
          {procedure ? <Link href={procedureAddress(procedure.id)}>{procedureLabel(procedure)}</Link> : '–'}
        </MetadataListItem>
        <MetadataListItem label={t('maintenance.maintainer')}><Maintainer of={maintainer} /></MetadataListItem>
        <MetadataListItem label={t('workOrders.estimate')}>{t('maintenance.duration', { count: terms.estimateMinutes })}</MetadataListItem>
        <MetadataListItem label={t('workPage.interval')}><Interval unit={terms.unit} every={terms.every} /></MetadataListItem>
        <MetadataListItem label={t('maintenance.startsOn')}>{day(terms.startsOn)}</MetadataListItem>
        <MetadataListItem label={t('workPage.time')}>{`${timeOf(terms.localMinute)} (${terms.timeZone})`}</MetadataListItem>
        <MetadataListItem label={t('workPage.endsOn')}>{terms.endsOn ? day(terms.endsOn) : '–'}</MetadataListItem>
        <MetadataListItem label={t('maintenance.months')}>
          {terms.months.length > 0 ? terms.months.map((one) => month.format(new Date(Date.UTC(2000, one - 1)))).join(', ') : t('maintenance.everyMonth')}
        </MetadataListItem>
        <MetadataListItem label={t('maintenance.skippedDays')}>{terms.skippedDays.map(day).join(', ') || '–'}</MetadataListItem>
        <MetadataListItem label={t('maintenance.warningDays')}>{t('workPage.distanceDay', { count: terms.warningDays })}</MetadataListItem>
      </MetadataList>
    </VStack>
  );
}

function Periods({ id, timeZone }: { id: string; timeZone: string }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const [today] = useState(() => todayIn(timeZone));
  const { data, error } = usePeriods({
    from: addDays(today, -DAYS_BACK), to: addDays(today, DAYS_AHEAD), site: null, asset: null, plan: id, category: null, status: null,
  }, address.page);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('maintenance.periods')}</Heading>
      <Text type="supporting" color="secondary">{t('maintenance.periodsHelp')}</Text>
      <ListFrame address={address} none={t('maintenance.noPeriods')} error={error} data={data}>
        <PeriodTable periods={data?.items ?? []} />
      </ListFrame>
    </VStack>
  );
}

function Versions({ revisions }: { revisions: PlanRevision[] }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('maintenance.versions')}</Heading>
      <RecordTable<PlanRevision & Record<string, unknown>>
        aria-label={t('maintenance.versions')}
        idKey="number"
        data={revisions}
        columns={[
          { key: 'number', header: t('maintenance.version'), width: proportional(1, { minWidth: CELL_WIDTH }) },
          {
            key: 'startsOn', header: t('maintenance.startsOn'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ terms }) => <Text>{day(terms.startsOn)}</Text>,
          },
          {
            key: 'reason', header: t('approvals.reason'), width: proportional(2, { minWidth: CELL_WIDTH }),
            renderCell: ({ reason }) => <Text>{reason ?? '–'}</Text>,
          },
          {
            key: 'createdBy', header: t('members.person'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ createdBy }) => <Text>{createdBy ?? '–'}</Text>,
          },
          {
            key: 'publishedAt', header: t('maintenance.publishedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ publishedAt }) => <Text>{publishedAt ? dateTime(publishedAt) : t('maintenance.state.Draft')}</Text>,
          },
        ]}
      />
    </VStack>
  );
}

function Details({ plan }: { plan: PlanDetails }) {
  const { t } = useTranslation();
  const { dateTime, dateTimeIn } = useDates();
  const { id, asset, state, nextDueAt, suspendedAt, suspendedBy, suspensionReason, current, draft, revisions } = plan;
  const timeZone = (current ?? draft)?.terms.timeZone;
  return (
    <VStack gap={6}>
      <PlanSteps plan={plan} />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.state')}><PlanBadge state={state} /></MetadataListItem>
        <MetadataListItem label={t('requests.asset')}><Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link></MetadataListItem>
        <MetadataListItem label={t('maintenance.next')}>{nextDueAt && timeZone ? dateTimeIn(timeZone, nextDueAt) : '–'}</MetadataListItem>
        {suspendedAt && <MetadataListItem label={t('maintenance.suspendedAt')}>{dateTime(suspendedAt)}</MetadataListItem>}
        {suspendedAt && <MetadataListItem label={t('maintenance.suspendedBy')}>{suspendedBy ?? '–'}</MetadataListItem>}
        {suspendedAt && <MetadataListItem label={t('approvals.reason')}>{suspensionReason ?? '–'}</MetadataListItem>}
      </MetadataList>
      {current && <Terms title={t('maintenance.current')} revision={current} />}
      {current && !draft && state === 'Active' && !asset.isSample && <ProposeInterval planId={id} />}
      {current?.procedure && <ArchivedProcedure id={current.procedure.id} />}
      {draft && <Terms title={t('maintenance.draft')} revision={draft} />}
      {current && <Periods id={id} timeZone={current.terms.timeZone} />}
      <Versions revisions={revisions} />
    </VStack>
  );
}

/** One maintenance plan: what counts, what waits, its periods and who changed it why. */
export default function PlanPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = usePlan(id);
  return (
    <Page
      title={data ? newestRevision(data)?.terms.title ?? data.asset.name : t('maintenance.plans')}
      actions={(
        <>
          {data && <Button label={t('departments.edit')} href={editPlanAddress(id)} />}
          <Link href={PLANS_ADDRESS}>{t('maintenance.all')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Details key={id} plan={data} />}
    </Page>
  );
}
