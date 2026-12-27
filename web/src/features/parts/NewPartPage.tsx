import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Page } from '../../shell/Page';
import { useOrgId } from '../assets/assets';
import { PartForm } from './PartForm';
import { partAddress, PARTS_ADDRESS, useRefreshStock } from './parts';

/** A new part of the catalog. It has no stock before something is received. */
export default function NewPartPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshStock();
  return (
    <Page title={t('parts.new')} actions={<Link href={PARTS_ADDRESS}>{t('parts.all')}</Link>}>
      <PartForm
        onSave={async ({ isActive: _isActive, ...body }) => {
          // A second try after a lost answer is only confirmed, without the part. The list shows it then.
          let next = PARTS_ADDRESS;
          await sendOnce(['part', orgId, body], async (headers) => {
            const { part } = await unwrap(api.POST('/api/v1/orgs/{orgId}/parts', { params: { path: { orgId } }, headers, body }));
            next = partAddress(part.id);
          });
          await refresh();
          await navigate(next, { replace: true });
        }}
      />
    </Page>
  );
}
