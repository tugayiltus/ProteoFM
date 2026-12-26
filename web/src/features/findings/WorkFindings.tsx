import { Button } from '@astryxdesign/core/Button';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import type { WorkOrderDetails } from '../workOrders/workOrders';
import { FindingTable } from './FindingTable';
import { NewFindingDialog } from './NewFindingDialog';
import { useFindingsOf } from './findings';

/** What was found during the work. */
export function WorkFindings({ workOrder }: { workOrder: WorkOrderDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [page, setPage] = useState(1);
  const [isReporting, setIsReporting] = useState(false);
  const { data, error } = useFindingsOf({ workOrderId: workOrder.id }, page);
  const canReport = workOrder.canWork || isAllowedIn(account, 'ManageWorkOrders', workOrder.facilityId);
  useFocusAfter(isReporting);
  return (
    <SettingsGroup title={t('findings.title')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('findings.noneHere')}</Text>}
      {data && data.items.length > 0 && <FindingTable label={t('findings.title')} items={data.items} />}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('findings.pages')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
      {canReport && <HStack><Button label={t('findings.report')} onClick={() => setIsReporting(true)} /></HStack>}
      {isReporting && <NewFindingDialog workOrder={workOrder} onClose={() => setIsReporting(false)} />}
    </SettingsGroup>
  );
}
