import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';

type TourStep = components['schemas']['TourStep'];

/** Where a step is done. Labels are printed from the assets. */
const TOUR_PAGES: Record<TourStep, string> = {
  Locations: '/locations', People: '/admin/invitations', Import: '/admin/imports', Labels: '/assets',
};

const tourKey = (orgId: string) => ['orgs', orgId, 'setup-tour'] as const;

function useTour() {
  const orgId = useSignedIn().organization.id;
  const client = useQueryClient();
  const params = { path: { orgId } };
  const tour = useQuery({
    queryKey: tourKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/settings/setup-tour', { params })),
  });
  const change = useMutation({
    mutationFn: (isOpen: boolean) => unwrap(api.PUT('/api/v1/orgs/{orgId}/settings/setup-tour', { params, body: { isOpen } })),
    onSettled: () => client.invalidateQueries({ queryKey: tourKey(orgId) }),
  });
  return { tour, change };
}

/** The next steps after an organization was opened. The server finds out from the records what is done. */
export function SetupTour() {
  const { t } = useTranslation();
  const { tour, change } = useTour();
  const error = <ProblemBanner error={tour.error ?? change.error} />;
  if (!tour.data?.isOpen) {
    return error;
  }

  return (
    <VStack gap={2}>
      <Heading level={3} accessibilityLevel={2}>{t('onboarding.tour')}</Heading>
      <Text type="supporting" color="secondary">{t('onboarding.tourHelp')}</Text>
      {error}
      <List aria-label={t('onboarding.tour')} hasDividers>
        {tour.data.steps.map(({ step, isDone }) => (
          <ListItem
            key={step}
            label={<Text>{t(`onboarding.${step}`)}</Text>}
            description={<Text type="supporting">{t(`onboarding.${step}Help`)}</Text>}
            href={TOUR_PAGES[step]}
            endContent={<Badge variant={isDone ? 'success' : 'neutral'} label={t(isDone ? 'organization.done' : 'organization.open')} />}
          />
        ))}
      </List>
      <HStack>
        <Button label={t('onboarding.closeTour')} variant="ghost" isLoading={change.isPending} onClick={() => change.mutate(false)} />
      </HStack>
    </VStack>
  );
}

/** Brings a closed tour back to the start page. */
export function ReopenTour() {
  const { t } = useTranslation();
  const { tour, change } = useTour();
  return (
    <>
      <ProblemBanner error={tour.error ?? change.error} />
      {tour.data && !tour.data.isOpen && (
        <HStack>
          <Button label={t('onboarding.openTour')} isLoading={change.isPending} onClick={() => change.mutate(true)} />
        </HStack>
      )}
    </>
  );
}
