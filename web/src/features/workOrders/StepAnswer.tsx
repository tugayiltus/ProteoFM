import { useMutationState } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useStep } from './fulfilment';

interface Props {
  step: ReturnType<typeof useStep>;
  /** The page shows the work as the server has it. */
  isCurrent: boolean;
}

/** What became of a step. It says "saved" only after the server has said so, and until something else is sent. */
export function StepAnswer({ step: { error, isSuccess, isOvertaken, submittedAt }, isCurrent }: Props) {
  const { t } = useTranslation();
  const isLatest = useMutationState({ select: ({ state }) => state.submittedAt }).every((at) => at <= submittedAt);
  return (
    <>
      {!isOvertaken && <ProblemBanner error={error} />}
      <Unconfirmed error={error} canRepeat={!isOvertaken} />
      {isSuccess && isLatest && isCurrent && <Done text={t('common.saved')} />}
    </>
  );
}
