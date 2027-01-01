import { List, ListItem } from '@astryxdesign/core/List';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useConnectedPeople, useOrgId, useRefresh } from './connections';

/** The members who sign in with the connection. */
export function PeopleGroup({ id }: { id: string }) {
  const { t } = useTranslation();
  const { date } = useDates();
  const orgId = useOrgId();
  const refresh = useRefresh();
  const { data: people, error } = useConnectedPeople(id);
  return (
    <SettingsGroup title={t('providers.people')}>
      <ProblemBanner error={error} />
      {!people && !error && <Spinner label={t('common.loading')} />}
      {people?.length === 0 && <Text type="body">{t('providers.noPeople')}</Text>}
      {people && people.length > 0 && (
        <List hasDividers>
          {people.map(({ id: identityId, displayName: name, email, subjectId, createdAt }) => (
            <ListItem
              key={identityId}
              label={name}
              description={<Text type="supporting">{`${email ?? subjectId} · ${t('security.connectedOn', { date: date(createdAt) })}`}</Text>}
              endContent={
                <ConfirmButton
                  label={t('providers.disconnectPerson', { name })}
                  question={t('providers.disconnectPersonConfirm', { name })}
                  onConfirm={async () => {
                    await unwrap(api.DELETE('/api/v1/orgs/{orgId}/auth-providers/{id}/identities/{identityId}', {
                      params: { path: { orgId, id, identityId } },
                    }));
                    await refresh();
                  }}
                >
                  {t('common.disconnect')}
                </ConfirmButton>
              }
            />
          ))}
        </List>
      )}
    </SettingsGroup>
  );
}
