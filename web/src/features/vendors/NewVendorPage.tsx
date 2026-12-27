import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { useOrgId } from '../assets/assets';
import { VendorForm } from './VendorForm';
import { useRefreshVendors, vendorAddress, VENDORS_ADDRESS } from './vendors';

/** A new vendor. Its contracts, papers and people come after that, on its page. */
export default function NewVendorPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshVendors();
  return (
    <Page title={t('vendors.new')} actions={<Link href={VENDORS_ADDRESS}>{t('vendors.all')}</Link>}>
      <VendorForm
        onSave={async (body) => {
          // A second try after a lost answer is only confirmed, without the vendor. The list shows it then.
          let next = VENDORS_ADDRESS;
          await sendOnce(['vendor', orgId, body], async (headers) => {
            const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/vendors', { params: { path: { orgId } }, headers, body }));
            next = vendorAddress(id);
          });
          await refresh();
          await navigate(next, { replace: true });
        }}
      />
    </Page>
  );
}
