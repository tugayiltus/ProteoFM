import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { startOfDay } from '../../shell/zonedTime';
import { DayInput } from '../assets/DayInput';
import { SiteFilter } from '../reports/SiteFilter';
import { periodAddress, periodOf, withDay } from '../reports/period';
import { useAllTeams } from '../teams/teams';
import { MeasurementTable } from './MeasurementTable';
import { newMeasurementAddress, useMeasurementKinds, useMeasurements } from './measurements';

/** The measurements of the sites that the person sees. */
export default function MeasurementsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { timeZone } = useDates();
  const address = useAddressFilter();
  const team = address.id('team');
  const kind = address.text('kind');
  const isOverdue = address.text('overdue') === 'yes';
  const hasAlarm = address.text('alarm') === 'yes';
  const { from, to } = periodOf((name) => (name === 'today' ? null : address.text(name)));
  const { data, error } = useMeasurements({
    search: useDebounced(address.search),
    site: address.id('site'),
    team,
    kind,
    isOverdue,
    hasAlarm,
    readFrom: from && startOfDay(from, timeZone),
    // The last day belongs to the filter, and the server leaves out the end.
    readTo: to && startOfDay(to, timeZone, 1),
    page: address.page,
  });
  const { data: kinds = [], error: kindsError } = useMeasurementKinds();
  const canSeeTeams = isAllowedSomewhere(account, 'ViewTeams');
  const { data: teams = [], error: teamsError } = useAllTeams(canSeeTeams);
  const day = (name: 'from' | 'to', value: string | null) => ({
    value: value ?? '',
    onChange: (next: string) => address.changeAll(periodAddress(withDay({ today: false, from, to }, name, next || null))),
    isRequired: false,
  });
  return (
    <Page
      title={t('nav.measurements')}
      actions={isAllowedSomewhere(account, 'ManageWorkOrders') && (
        <Button label={t('measurements.new')} variant="primary" href={newMeasurementAddress()} />
      )}
    >
      <ListFrame
        address={address}
        searchLabel={t('measurements.search')}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewAssets']} />
            <Selector
              label={t('measurements.kind')}
              value={kind}
              placeholder={t('measurements.anyKind')}
              options={kinds.map((value) => ({ value, label: value }))}
              onChange={(value) => address.change('kind', value)}
              hasClear
              hasSearch
            />
            {canSeeTeams && (
              <Selector
                label={t('approvals.team')}
                value={team}
                placeholder={t('workOrders.anyTeam')}
                options={teams.map(({ id, name }) => ({ value: id, label: name }))}
                onChange={(value) => address.change('team', value)}
                hasClear
                hasSearch
              />
            )}
            <DayInput label={t('measurements.readFrom')} input={day('from', from)} />
            <DayInput label={t('measurements.readTo')} input={day('to', to)} />
            <CheckboxInput
              label={t('measurements.onlyAlarm')}
              value={hasAlarm}
              onChange={(value) => address.change('alarm', value ? 'yes' : null)}
            />
            <CheckboxInput
              label={t('meters.onlyOverdue')}
              value={isOverdue}
              onChange={(value) => address.change('overdue', value ? 'yes' : null)}
            />
          </>
        )}
        none={t('measurements.none')}
        error={error ?? kindsError ?? teamsError}
        data={data}
      >
        <MeasurementTable label={t('nav.measurements')} items={data?.items ?? []} />
      </ListFrame>
    </Page>
  );
}
