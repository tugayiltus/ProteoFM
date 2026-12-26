import { Banner } from '@astryxdesign/core/Banner';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PositionError } from './position';

/** What went wrong while the place was measured or sent. Without a position nothing counts. */
export function PositionProblemBanner({ error }: { error: Error | null }) {
  const { t } = useTranslation();
  return error instanceof PositionError
    ? <Banner role="alert" status="error" container="card" title={t(`fieldRules.position.${error.reason}`)} />
    : <ProblemBanner error={error} />;
}
