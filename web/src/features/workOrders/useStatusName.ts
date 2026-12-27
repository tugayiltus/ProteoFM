import { useTranslation } from 'react-i18next';
import { useSignedIn } from '../../shell/useSignedIn';
import type { WorkOrderStatus } from './workOrders';

/** Names a state of work as the organization calls it, or else as the app does. */
export function useStatusName() {
  const { t, i18n } = useTranslation();
  const { statusNames } = useSignedIn();
  return (status: WorkOrderStatus) => (
    statusNames?.find((own) => own.status === status)?.names[i18n.language] ?? t(`workStatus.${status}`)
  );
}
