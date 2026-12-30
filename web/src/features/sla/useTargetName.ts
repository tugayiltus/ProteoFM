import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { useSignedIn } from '../../shell/useSignedIn';
import { useMemberName } from '../members/members';
import { useAllTeams } from '../teams/teams';
import type { EscalationTarget } from './handoverValues';

/** The name of the team or the person who gets work, or a text that says that it is not known here. */
export function useTargetName(target: EscalationTarget | null) {
  const { t } = useTranslation();
  const canSeeTeams = isAllowed(useSignedIn(), 'ViewTeams');
  const { data: teams } = useAllTeams(canSeeTeams && Boolean(target?.teamId));
  const person = useMemberName(target?.assigneeId ?? null);
  return teams?.find(({ id }) => id === target?.teamId)?.name ?? person ?? t('escalations.unknownTarget');
}
