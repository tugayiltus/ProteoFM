import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { fieldLabel, reasonText, useImportIssues, type ImportDetails } from './imports';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const ROW_WIDTH = 80;
const RESULT_WIDTH = 120;
const COLUMN_WIDTH = 160;
const REASON_WIDTH = 280;

type Row = ImportDetails['issues']['items'][number] & Record<string, unknown> & { key: string };

/** The rows that are faulty or skipped, with the reason. It never shows a value of the file. */
export function ImportIssues({ details }: { details: ImportDetails }) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const { data, error } = useImportIssues(details, page);
  const { total } = details.issues;
  if (total === 0) {
    return null;
  }

  return (
    <VStack gap={3}>
      <Text type="supporting">{t('imports.rowHelp')}</Text>
      {details.errorCount > total && <Text type="supporting">{t('imports.moreErrors', { shown: total, total: details.errorCount })}</Text>}
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <RecordTable<Row>
          aria-label={t('imports.issues')}
          data={data.issues.items.map((issue, index) => ({ ...issue, key: String(index) }))}
          idKey="key"
          columns={[
            { key: 'row', header: t('imports.row'), width: proportional(1, { minWidth: ROW_WIDTH }) },
            {
              key: 'isSkipped',
              header: t('imports.result'),
              width: proportional(1, { minWidth: RESULT_WIDTH }),
              renderCell: ({ isSkipped }) => t(isSkipped ? 'imports.isSkipped' : 'imports.isFaulty'),
            },
            {
              key: 'column',
              header: t('imports.field'),
              width: proportional(2, { minWidth: COLUMN_WIDTH }),
              renderCell: ({ column }) => (column === null ? '' : fieldLabel(t, column)),
            },
            {
              key: 'code',
              header: t('imports.reason'),
              width: proportional(4, { minWidth: REASON_WIDTH }),
              renderCell: ({ code }) => reasonText(t, code),
            },
          ]}
        />
      )}
      {total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('imports.issues') })} page={page} onChange={setPage} totalItems={total} pageSize={PAGE_SIZE} />}
    </VStack>
  );
}
