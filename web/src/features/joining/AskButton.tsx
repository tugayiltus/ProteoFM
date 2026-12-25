import { Button } from '@astryxdesign/core/Button';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';

/** Sends the request of a person whose account is known already. */
export function AskButton({ code, onAsked }: { code: string; onAsked: () => void }) {
  const { t } = useTranslation();
  const ask = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/join/request', { body: { code, displayName: null, password: null } })),
    onSuccess: onAsked,
  });
  return (
    <>
      <ProblemBanner error={ask.error} />
      <Button label={t('join.ask')} variant="primary" size="lg" isLoading={ask.isPending} onClick={() => ask.mutate()} />
    </>
  );
}
