import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PartForm } from './PartForm';
import { partAddress, usePart, useStockChanges, type PartItem } from './parts';

function EditPart({ part, onReload }: { part: PartItem; onReload: () => void }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the part is read again behind the form.
  const [start] = useState(part);
  const { changePart } = useStockChanges();
  return (
    <PartForm
      edited={start}
      onReload={onReload}
      onSave={async (content) => {
        await changePart(start.id, { ...content, version: start.version });
        await navigate(partAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes what is known about a part. Its stock stays. */
export default function EditPartPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = usePart(id);
  const [round, setRound] = useState(0);
  const reload = async () => {
    await refetch();
    setRound((count) => count + 1);
  };
  return (
    <Page title={t('parts.edit')} actions={<Link href={partAddress(id)}>{t('parts.back')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <EditPart key={`${id} ${round}`} part={data.part} onReload={() => void reload()} />}
    </Page>
  );
}
