import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { typeName } from '../workCatalog/workCatalog';
import { ProcedureList } from './ProcedureList';
import { Sector } from './labels';
import { previewAddress, procedureAddress, PROCEDURES_ADDRESS, type ProcedureItem } from './procedures';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;

/** The forms that can be filled in now: the newest version of every published procedure, ready to be tried on the phone. */
export default function FormsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  return (
    <Page title={t('procedures.forms')} actions={<Link href={PROCEDURES_ADDRESS}>{t('procedures.title')}</Link>}>
      <Text type="supporting" color="secondary">{t('procedures.formsHelp')}</Text>
      <ProcedureList address={address} state="Published" none={t('procedures.noForms')}>
        {(items) => (
          <RecordTable<ProcedureItem & Record<string, unknown>>
            aria-label={t('procedures.forms')}
            idKey="id"
            data={items}
            columns={[
              {
                key: 'title', header: t('procedures.name'), width: proportional(2, { minWidth: TITLE_WIDTH }),
                renderCell: ({ id, title, code, publishedNumber }) => (
                  <VStack gap={0}>
                    <Link href={publishedNumber === null ? procedureAddress(id) : previewAddress(id, publishedNumber)}>{title}</Link>
                    <Text type="supporting" color="secondary">{code}</Text>
                  </VStack>
                ),
              },
              {
                key: 'publishedNumber', header: t('procedures.version'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ publishedNumber }) => publishedNumber ?? '–',
              },
              {
                key: 'sector', header: t('procedures.sector'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: (procedure) => <Sector procedure={procedure} />,
              },
              {
                key: 'workType', header: t('approvals.workType'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ workType }) => (workType ? typeName(t, workType) : '–'),
              },
            ]}
          />
        )}
      </ProcedureList>
    </Page>
  );
}
