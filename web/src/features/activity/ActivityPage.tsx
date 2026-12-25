import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeriodFilter } from '../reports/PeriodFilter';
import { SiteFilter } from '../reports/SiteFilter';
import { periodOf } from '../reports/period';
import { ActivityTable } from './ActivityTable';
import { PersonFilter } from './PersonFilter';
import { useActivities } from './activities';

const ACTIVITY_RIGHTS = ['ViewWorkOrders', 'ViewAssets'] as const;

/** What happened with work orders and assets, the newest first. */
export default function ActivityPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const period = periodOf(address.text);
  const canSeePeople = isAllowedSomewhere(useSignedIn(), 'ViewMembers');
  const person = canSeePeople ? address.text('person') : null;
  const { data, error } = useActivities({ site: address.text('site'), person, period, page: address.page });
  return (
    <Page title={t('activity.title')}>
      <ListFrame
        address={address}
        filters={(
          <>
            <PeriodFilter address={address} period={period} />
            <SiteFilter address={address} rights={ACTIVITY_RIGHTS} />
            {canSeePeople && <PersonFilter address={address} />}
          </>
        )}
        none={t('activity.none')}
        error={error}
        data={data}
      >
        <ActivityTable items={data?.items ?? []} />
      </ListFrame>
    </Page>
  );
}
