import { Selector } from '@astryxdesign/core/Selector';
import { useTranslation } from 'react-i18next';
import { isAllowedIn, type Permission } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { sampleName } from '../../shell/samples';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { useLocationTree } from '../locations/locations';

/** An asset with the site in which it stands. */
export interface Target { site: string; asset: Entry | null }

/** Chooses the site and then the asset. On the card of an asset there is nothing to choose. */
export function AssetChoice({ value: { site, asset }, onChange, permission, status }: {
  value: Target; onChange: (value: Target) => void;
  /** Only sites where the person may do this are offered. */
  permission: Permission;
  status: ReturnType<Form<string>['field']>['status'];
}) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: tree, error, isPending } = useLocationTree();
  const sites = (tree ?? []).filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, permission, id));
  return (
    <>
      <ProblemBanner error={error} />
      <Selector
        label={t('members.site')}
        value={site}
        placeholder={t('common.choose')}
        options={sites.map((one) => ({ value: one.id, label: sampleName(t, one) }))}
        onChange={(next) => onChange({ site: next, asset: null })}
        isRequired
        isLoading={isPending}
        {...(status && !site && { status })}
      />
      {site && (
        <AssetPicker
          key={site}
          label={t('requests.asset')}
          placeholder={t('checks.findAsset')}
          site={site}
          value={asset}
          onChange={(next) => onChange({ site, asset: next })}
          status={status}
        />
      )}
    </>
  );
}
