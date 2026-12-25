import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useStep } from './fulfilment';

/** What became of a step. It says "saved" only after the server has said so. */
export function StepAnswer({ step: { error, isSuccess } }: { step: ReturnType<typeof useStep> }) {
  const { t } = useTranslation();
  return (
    <>
      <ProblemBanner error={error} />
      <Unconfirmed error={error} />
      {isSuccess && <Done text={t('common.saved')} />}
    </>
  );
}
