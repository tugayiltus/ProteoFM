import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { editProcedureAddress, procedureAddress, procedureLabel } from '../procedures/procedures';
import { Section } from './labels';
import { useManualProcedures } from './manuals';

type ManualProcedure = components['schemas']['ManualProcedure'];

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;
const REVIEW_WIDTH = 155;

/** Where the steps of a manual are used, so that somebody can look at them after it ended. */
export function ManualProcedures({ manualId }: { manualId: string }) {
  const { t } = useTranslation();
  const { data, error } = useManualProcedures(manualId);
  return (
    <Section title={t('manuals.procedures')} help={t('manuals.proceduresHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Text>{t('manuals.noProcedures')}</Text>}
      {data && data.length > 0 && (
        <RecordTable<ManualProcedure & Record<string, unknown>>
          aria-label={t('manuals.procedures')}
          idKey="id"
          data={data}
          columns={[
            {
              key: 'title', header: t('procedures.name'), width: proportional(1.8, { minWidth: TITLE_WIDTH }),
              renderCell: (procedure) => (
                // Only the draft of an active procedure can be edited. The rest can be read.
                <Link href={(procedure.isActive && procedure.isInDraft ? editProcedureAddress : procedureAddress)(procedure.id)}>
                  {procedureLabel(procedure)}
                </Link>
              ),
            },
            {
              key: 'isInDraft', header: t('manuals.inDraft'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ isInDraft }) => t(isInDraft ? 'common.yes' : 'common.no'),
            },
            {
              key: 'publishedNumber', header: t('manuals.inVersion'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ publishedNumber }) => publishedNumber ?? '–',
            },
            {
              key: 'needsReview', header: t('manuals.review'), width: proportional(1, { minWidth: REVIEW_WIDTH }),
              renderCell: ({ needsReview }) => (needsReview ? <Badge variant="warning" label={t('manuals.reviewOpen')} /> : '–'),
            },
          ]}
        />
      )}
    </Section>
  );
}
