import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { VendorForm } from './VendorForm';
import { useVendor, useVendorChanges, vendorAddress, type VendorDetails } from './vendors';

function EditVendor({ vendor, onReload }: { vendor: VendorDetails; onReload: () => void }) {
  const navigate = useNavigate();
  // What the person saw stays the base, also when the vendor is read again behind the form.
  const [start] = useState(vendor);
  const { change } = useVendorChanges();
  return (
    <VendorForm
      edited={start}
      onReload={onReload}
      onSave={async (values) => {
        await change(start.id, { values, version: start.version });
        await navigate(vendorAddress(start.id), { replace: true });
      }}
    />
  );
}

/** Changes what is known about a vendor. */
export default function EditVendorPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error, refetch } = useVendor(id);
  const [round, setRound] = useState(0);
  const reload = async () => {
    await refetch();
    setRound((count) => count + 1);
  };
  return (
    <Page title={t('vendors.edit')} actions={<Link href={vendorAddress(id)}>{t('vendors.back')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <EditVendor key={`${id} ${round}`} vendor={data} onReload={() => void reload()} />}
    </Page>
  );
}
