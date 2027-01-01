import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { partEntry, usePart } from '../parts/parts';
import { RequestDialog, WorkRequestDialog } from './RequestDialog';
import { usePurchaseNeeds } from './purchasing';

/** What another page has filled in already. Nothing is sent before the person says so. */
interface Prepared { partId: string; facilityId: string; quantity: number | null; onClose: () => void }

function ForWork({ workOrderId, facilityId, partId, quantity, onClose }: Prepared & { workOrderId: string }) {
  const { t } = useTranslation();
  const { data, error } = usePurchaseNeeds(workOrderId);
  const need = data?.find((one) => one.partId === partId);
  if (!data) {
    return error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />;
  }

  return need && need.missing > 0
    ? <WorkRequestDialog workOrder={{ id: workOrderId, facilityId }} need={need} quantity={quantity ?? undefined} onClose={onClose} />
    : <Text>{t('purchases.nothingToAsk')}</Text>;
}

function ForSite({ facilityId, partId, quantity, onClose }: Prepared) {
  const { t } = useTranslation();
  const { data, error } = usePart(partId);
  if (!data) {
    return error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />;
  }

  return <RequestDialog start={{ part: partEntry(data.part), facilityId, quantity: quantity?.toString() ?? '' }} onClose={onClose} />;
}

/** A request that a link has prepared, for one work order or for a site. */
export function PreparedRequest({ workOrderId, ...prepared }: Prepared & { workOrderId: string | null }) {
  return workOrderId ? <ForWork workOrderId={workOrderId} {...prepared} /> : <ForSite {...prepared} />;
}
