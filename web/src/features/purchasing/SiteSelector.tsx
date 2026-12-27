import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, type Permission } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';

/** The active sites in which the person has one of these rights. */
export function SiteSelector({ permissions, field }: { permissions: readonly Permission[]; field: ReturnType<Form<string>['field']> }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useLocationTree();
  const sites = (data ?? []).filter(({ id, kind, isActive }) => (
    kind === 'Facility' && isActive && permissions.some((permission) => isAllowedIn(account, permission, id))
  ));
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        {...field}
        label={t('members.site')}
        placeholder={t('common.choose')}
        options={sites.map((site) => namedOption(t, site))}
        hasSearch
      />
    </>
  );
}
