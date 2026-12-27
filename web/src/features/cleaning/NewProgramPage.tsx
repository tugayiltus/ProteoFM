import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useLocationTree } from '../locations/locations';
import { ProgramForm } from './ProgramForm';
import { programAddress, PROGRAMS_ADDRESS, useProgramChanges } from './programs';

/** A new cleaning program. The address can name the site that it is about. */
export default function NewProgramPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { id: idOf } = useAddressFilter();
  const { create } = useProgramChanges();
  const { data: tree, error } = useLocationTree();
  return (
    <Page title={t('cleaningPrograms.new')} actions={<Link href={PROGRAMS_ADDRESS}>{t('cleaningPrograms.all')}</Link>}>
      <ProblemBanner error={error} />
      {!tree && !error && <Spinner label={t('common.loading')} />}
      {tree && (
        <ProgramForm
          tree={tree}
          site={idOf('site')}
          onSave={async (facilityId, terms, cleaning) => {
            const id = await create({ facilityId, terms, cleaning });
            await navigate(id ? programAddress(id) : PROGRAMS_ADDRESS, { replace: true });
          }}
        />
      )}
    </Page>
  );
}
