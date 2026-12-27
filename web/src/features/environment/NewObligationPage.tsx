import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useLocationTree } from '../locations/locations';
import { ObligationForm } from './ObligationForm';
import { obligationAddress, OBLIGATIONS_ADDRESS, useCreateObligation } from './environment';

/** A new obligation. Its limits and documents follow on its own page. */
export default function NewObligationPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const create = useCreateObligation();
  const { data: tree, error } = useLocationTree();
  return (
    <Page title={t('environment.new')} actions={<Link href={OBLIGATIONS_ADDRESS}>{t('environment.all')}</Link>}>
      <ProblemBanner error={error} />
      {!tree && !error && <Spinner label={t('common.loading')} />}
      {tree && (
        <ObligationForm
          tree={tree}
          onSave={async (values) => {
            const made = await create(values);
            await navigate(made ? obligationAddress(made.item.id) : OBLIGATIONS_ADDRESS, { replace: true });
          }}
        />
      )}
    </Page>
  );
}
