import { Pagination } from '@astryxdesign/core/Pagination';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { FindingTable } from './FindingTable';
import { useFindingsOf } from './findings';

/** What came out of an inspection. Without a finding there is nothing to show. */
export function InspectionFindings({ inspectionId }: { inspectionId: string }) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const { data, error } = useFindingsOf({ inspectionId }, page);
  if (!error && !data?.total) {
    return null;
  }

  return (
    <SettingsGroup title={t('findings.title')}>
      <ProblemBanner error={error} />
      {data && data.items.length > 0 && <FindingTable isFolded label={t('findings.title')} items={data.items} />}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('findings.pages')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </SettingsGroup>
  );
}
