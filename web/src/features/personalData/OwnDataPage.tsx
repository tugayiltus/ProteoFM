import { Text } from '@astryxdesign/core/Text';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { ApiError, api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useSignedIn } from '../../shell/useSignedIn';
import { NewDataRequest } from './NewDataRequest';
import { OwnRequests } from './OwnRequests';
import { ProviderCheck } from './ProviderCheck';
import { WayOut } from './WayOut';

const REFUSED = 401;

/** What a person can do about the own data. The three ways are separate, and none of them starts another one. */
export default function OwnDataPage() {
  const { t } = useTranslation();
  const [search] = useSearchParams();
  const refusal = search.get('error');
  const { organization: { id: orgId, name }, vendorId } = useSignedIn();
  const { data: settings, error } = useQuery({
    // The settings of an organization are not for a person of a vendor.
    enabled: vendorId === null,
    queryKey: ['orgs', orgId, 'settings'],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/settings', { params: { path: { orgId } } })),
  });
  return (
    <Page title={t('personalData.title')}>
      {refusal && <ProblemBanner error={new ApiError(REFUSED, refusal)} />}
      <ProblemBanner error={error} />
      <ProviderCheck />
      {settings?.personalDataNote && (
        <SettingsGroup title={t('personalData.noteOf', { name })}><Text>{settings.personalDataNote}</Text></SettingsGroup>
      )}
      <NewDataRequest />
      <OwnRequests />
      <WayOut
        way="leave"
        title={t('personalData.leave', { name })}
        help={t('personalData.leaveHelp')}
        warning={t('personalData.leaveWarning', { name })}
        action={t('personalData.leave', { name })}
      />
      <WayOut
        way="close"
        title={t('personalData.close')}
        help={t('personalData.closeHelp')}
        warning={t('personalData.closeWarning')}
        action={t('personalData.close')}
      />
    </Page>
  );
}
