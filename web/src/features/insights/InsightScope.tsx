import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, useAsset } from '../assets/assets';
import { inspectionAddress, useInspection } from '../inspections/inspections';
import { useLocationTree } from '../locations/locations';
import { measurementAddress, useMeasurement } from '../measurements/measurements';
import { useCatalogue } from '../reportCatalogue/catalogue';
import { resultAddress } from '../reportCatalogue/result';
import { usePeriodText } from '../reports/usePeriodText';
import { useAllTeams } from '../teams/teams';
import type { InsightSubject } from './insights';
import { useUnreadLabel } from './useUnreadLabel';

interface Fact { label: string; value: ReactNode }

const NOTHING_MORE: readonly Fact[] = [];

function MeasurementLink({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data } = useMeasurement(id);
  return <Link href={measurementAddress(id)}>{data?.measurement.name ?? t('measurements.measurement')}</Link>;
}

function InspectionLink({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data } = useInspection(id);
  return <Link href={inspectionAddress(id)}>{data?.item.procedure.title ?? t('inspections.one')}</Link>;
}

/** The report with the same filter. Its page lists the records behind the figures. */
function ReportLink({ id, subject: { from, to, facilityId, teamId, assetId } }: { id: string; subject: InsightSubject }) {
  const { t } = useTranslation();
  const { data } = useCatalogue();
  const name = data?.find((report) => report.id === id)?.name ?? t('reportResult.report');
  return <Link href={resultAddress(id, { from, to, facilityId, teamId, assetId })}>{name}</Link>;
}

/** The filter of a report in words. A record that the person cannot see any more still counts as part of the filter. */
function useFilterFacts({ facilityId, teamId, assetId }: InsightSubject): Fact[] {
  const { t } = useTranslation();
  const account = useSignedIn();
  const tree = useLocationTree();
  const teams = useAllTeams(Boolean(teamId) && isAllowedSomewhere(account, 'ViewTeams'));
  const asset = useAsset(assetId && isAllowedSomewhere(account, 'ViewAssets') ? assetId : null);
  const unread = useUnreadLabel();
  const nameOf = (name: string | undefined, { isLoading, error }: { isLoading: boolean; error: Error | null }) => (
    name ?? (isLoading || error ? unread(error) : t('insights.hiddenChoice'))
  );
  const chosen: Fact[] = [
    ...(facilityId ? [{ label: t('members.site'), value: nameOf(tree.data?.find(({ id }) => id === facilityId)?.name, tree) }] : []),
    ...(teamId ? [{ label: t('approvals.team'), value: nameOf(teams.data?.find(({ id }) => id === teamId)?.name, teams) }] : []),
    ...(assetId ? [{ label: t('requests.asset'), value: nameOf(asset.data && assetEntry(t, asset.data).label, asset) }] : []),
  ];
  return chosen.length > 0 ? chosen : [{ label: t('insights.filter'), value: t('insights.noFilter') }];
}

function Facts({ facts }: { facts: readonly Fact[] }) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('insights.scope')} help={t('insights.scopeHelp')}>
      <MetadataList label={HALF_FOR_LABELS}>
        {facts.map(({ label, value }) => <MetadataListItem key={label} label={label}>{value}</MetadataListItem>)}
      </MetadataList>
    </SettingsGroup>
  );
}

function FilteredFacts({ subject, before, after }: { subject: InsightSubject; before: readonly Fact[]; after: readonly Fact[] }) {
  const filter = useFilterFacts(subject);
  return <Facts facts={[...before, ...filter, ...after]} />;
}

/** What the facts are about: the source as a link, the days, the unit, the filter and the time at which the data was read. */
export function InsightScope({ subject, unit, readAt, more = NOTHING_MORE }: {
  subject: InsightSubject; unit: string | null; readAt: string; more?: readonly Fact[];
}) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const period = usePeriodText()({ today: false, from: subject.from ?? null, to: subject.to ?? null });
  const { meterId, inspectionId, reportId } = subject;
  const before: Fact[] = [
    ...(meterId ? [{ label: t('measurements.measurement'), value: <MeasurementLink id={meterId} /> }] : []),
    ...(inspectionId ? [{ label: t('inspections.one'), value: <InspectionLink id={inspectionId} /> }] : []),
    ...(reportId ? [{ label: t('reportResult.report'), value: <ReportLink id={reportId} subject={subject} /> }] : []),
    ...(period ? [{ label: t('insights.period'), value: period }] : []),
    ...(unit ? [{ label: t('insights.unit'), value: unit }] : []),
  ];
  const after: Fact[] = [{ label: t('insights.readAt'), value: dateTime(readAt) }, ...more];
  return reportId ? <FilteredFacts subject={subject} before={before} after={after} /> : <Facts facts={[...before, ...after]} />;
}
