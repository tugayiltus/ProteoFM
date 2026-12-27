import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import type { Entry } from '../assets/assets';
import { AssignDialog } from '../workOrders/AssignDialog';
import { useRefreshWorkOrders, useWorkOrder, workOrderAddress, type WorkOrderItem } from '../workOrders/workOrders';

/**
 * Gives the work of a card to somebody else. The team and the department stay, and the version is that of the card, so the
 * server refuses the change when somebody was faster.
 */
export function WorkAssignDialog({ item, person, onClose }: {
  item: WorkOrderItem;
  /** On whom the card was dropped, null for nobody. Without a drop the present person stays chosen. */
  person?: Entry | null;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const { data, error } = useWorkOrder(item.id);
  const refresh = useRefreshWorkOrders();
  if (data?.canAssign) {
    return <AssignDialog workOrder={{ ...data, version: item.version }} person={person} onClose={onClose} />;
  }

  return (
    <EditDialog
      title={t('workOrders.assign')}
      subtitle={`${item.number} · ${item.title}`}
      error={error}
      isUnsaved={false}
      isSaving={false}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Text>{t('workforce.cannotAssign')}</Text>}
      <Link href={workOrderAddress(item.id)}>{t('workBoard.open')}</Link>
    </EditDialog>
  );
}
