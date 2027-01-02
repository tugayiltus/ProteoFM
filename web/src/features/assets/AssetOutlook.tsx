import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useAssetMaintenance } from '../maintenance/maintenance';
import { HealthBadge } from '../reliability/HealthBadge';
import { useAssetHealth } from '../reliability/health';
import { useAmounts } from '../reports/useAmounts';
import { EVERY_WORK, useWorkOrders } from '../workOrders/workFilter';
import { WORK_ORDERS_ADDRESS } from '../workOrders/workOrders';

/** What stands in the place of a fact until the server has answered. */
function NotYet({ error }: { error: Error | null }) {
  const { t } = useTranslation();
  return error ? <ProblemBanner error={error} /> : <Spinner size="sm" label={t('common.loading')} />;
}

export function HealthNow({ id }: { id: string }) {
  const { data, error } = useAssetHealth(id);
  return data ? <HealthBadge state={data.state} /> : <NotYet error={error} />;
}

/** The next maintenance in the time of its plan. */
export function NextMaintenance({ id }: { id: string }) {
  const { dateTime, dateTimeIn } = useDates();
  const { data, error } = useAssetMaintenance(id);
  if (!data) {
    return <NotYet error={error} />;
  }

  const { nextDueAt, plans } = data;
  const zone = plans.find((plan) => plan.nextDueAt === nextDueAt)?.timeZone;
  return <Text>{nextDueAt ? (zone ? dateTimeIn(zone, nextDueAt) : dateTime(nextDueAt)) : '–'}</Text>;
}

/** How much work is open at the asset, with the way to it. */
export function OpenWork({ id }: { id: string }) {
  const { timeZone } = useDates();
  const { count } = useAmounts();
  const { data, error } = useWorkOrders({ ...EVERY_WORK, asset: id, measure: 'Open' }, timeZone, 1);
  return data
    ? <Link href={`${WORK_ORDERS_ADDRESS}?measure=Open&asset=${id}`}>{count(data.total)}</Link>
    : <NotYet error={error} />;
}
