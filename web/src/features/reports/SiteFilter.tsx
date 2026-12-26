import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, type Permission } from '../../api/session';
import { namedOption } from '../../shell/samples';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';

interface Props {
  address: ReturnType<typeof useAddressFilter>;
  /** One of these rights in a site is enough to choose it. */
  rights: readonly Permission[];
}

/** The sites in which the person has a right. The choice stands in the address. */
export function SiteFilter({ address, rights }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: tree } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && rights.some((right) => isAllowedIn(account, right, id)));
  return (
    <Selector
      label={t('members.site')}
      value={address.id('site')}
      placeholder={t('members.anySite')}
      options={sites.map((item) => namedOption(t, item))}
      onChange={(value) => address.change('site', value)}
      hasClear
      hasSearch
    />
  );
}
