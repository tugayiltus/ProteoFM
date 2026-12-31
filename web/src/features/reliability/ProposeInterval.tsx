import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, ApiError, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useOrgId } from '../assets/assets';
import { openProposalsAddress, proposalAddress } from './proposals';
import { useSendReliability } from './reliability';

const ALREADY_OPEN = 'interval_proposal.already_open';
const TOO_LITTLE = 'interval_proposal.insufficient_data';

/** Asks for another interval of a plan. The plan itself stays as it is. */
export function ProposeInterval({ planId }: { planId: string }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const navigate = useNavigate();
  const { refresh } = useSendReliability();
  const { create } = useCreateOnce();
  const ask = useMutation({
    mutationFn: async () => {
      const id = await create((headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/interval-proposals', {
        params: { path: { orgId } }, body: { planId }, headers,
      })));
      await refresh();
      await navigate(id ? proposalAddress(id) : openProposalsAddress(planId));
    },
  });
  const isAlreadyOpen = ask.error instanceof ApiError && ask.error.code === ALREADY_OPEN;
  return (
    <VStack gap={3}>
      <HStack gap={3} vAlign="center" wrap="wrap">
        <Button label={t('intervals.ask')} isLoading={ask.isPending} onClick={() => ask.mutate()} />
        {isAlreadyOpen && <Link href={openProposalsAddress(planId)}>{t('intervals.seeOpen')}</Link>}
      </HStack>
      <ProblemBanner error={ask.error} texts={{ [TOO_LITTLE]: t('intervals.tooLittle') }} />
    </VStack>
  );
}
