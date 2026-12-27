import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError, api, unwrap } from '../../api/client';
import { useSession, type Account } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { NEW_ORGANIZATION, useRegistrationStatus } from '../onboarding/onboarding';
import { signInTo } from './accountLink';

type Organization = Account['organizations'][number];

const needsSignIn = (error: unknown) => error instanceof ApiError && error.code === 'auth.reauthentication_required';

export default function OrganizationsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { enter } = useSession();
  const change = useMutation({
    mutationFn: async ({ id }: Organization) => {
      await unwrap(api.POST('/api/v1/auth/organization', { body: { organizationId: id } }));
      await enter('/');
    },
  });
  const target = change.variables;
  const { data: registration } = useRegistrationStatus();
  return (
    <Page
      title={t('organizations.title')}
      actions={registration?.isOpen && <Button label={t('onboarding.newTitle')} href={NEW_ORGANIZATION} />}
    >
      <Text type="body">{t('organizations.intro')}</Text>
      {target && needsSignIn(change.error)
        ? (
          <Banner
            role="alert"
            status="warning"
            container="card"
            title={t('organizations.reauthenticate', { name: target.name })}
            endContent={<Button label={t('organizations.signInTo', { name: target.name })} href={signInTo(target.slug)} />}
          />
        )
        : <ProblemBanner error={change.error} />}
      <List hasDividers>
        {account.organizations.map((organization) => (
          <ListItem
            key={organization.id}
            label={organization.name}
            endContent={organization.id === account.organization.id
              ? <Text type="supporting" color="secondary">{t('organizations.current')}</Text>
              : (
                <Button
                  label={t('organizations.open', { name: organization.name })}
                  isLoading={change.isPending && target?.id === organization.id}
                  onClick={() => change.mutate(organization)}
                >
                  {t('common.open')}
                </Button>
              )}
          />
        ))}
      </List>
    </Page>
  );
}
