import { Banner } from '@astryxdesign/core/Banner';
import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { procedureAddress } from './procedures';

/** Why the draft cannot be saved: the procedure is archived, or the person may not write procedures. */
export type Closed = 'archived' | 'forbidden';

export function ClosedNote({ closed, procedureId }: { closed: Closed; procedureId: string }) {
  const { t } = useTranslation();
  return (
    <Banner
      status="info"
      container="card"
      title={t(closed === 'archived' ? 'problem.procedure_archived' : 'problem.auth_forbidden')}
      endContent={<Link href={procedureAddress(procedureId)}>{t('procedures.toProcedure')}</Link>}
    />
  );
}
