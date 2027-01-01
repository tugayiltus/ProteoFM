import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useOrgId } from '../assets/assets';
import { useAmounts } from '../reports/useAmounts';
import { SYNC_NUMBERS, useRefreshIntegrations } from './integrations';

/** Asks the outside system for all its records. Each of them counts once, however often this runs. */
export function SyncGroup({ connectionId }: { connectionId: string }) {
  const { t } = useTranslation();
  const { count } = useAmounts();
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  const sync = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/connectors/{id}/sync', { params: { path: { orgId, id: connectionId } } })),
    // What came before a failure is kept, so the numbers of the page change then as well.
    onSettled: () => refresh(),
  });
  return (
    <SettingsGroup title={t('integrations.sync.title')} help={t('integrations.sync.help')}>
      <ProblemBanner error={sync.error} />
      <HStack><Button label={t('integrations.sync.run')} isLoading={sync.isPending} onClick={() => sync.mutate()} /></HStack>
      {sync.data && (
        <>
          <Done text={t('integrations.sync.done')} />
          {/* Beside these long names a phone leaves no room for the numbers. */}
          <MetadataList label={{ position: 'top' }}>
            {SYNC_NUMBERS.map((name) => (
              <MetadataListItem key={name} label={t(`integrations.sync.${name}`)}>{count(sync.data[name])}</MetadataListItem>
            ))}
          </MetadataList>
        </>
      )}
    </SettingsGroup>
  );
}
