import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { useMemberName } from '../members/members';
import { useAllTeams } from '../teams/teams';
import { PERSON, TEAM, type TargetFields } from './handoverValues';

interface Props {
  fields: TargetFields;
  labels: { kind: string; nobody: string; team: string; person: string };
  form: Form<string>;
  /** Offers only the teams and the people of this site. */
  facilityId: string | null;
}

/** A team or a person who gets work. Only one of the two is possible. */
export function TargetChoice({ fields, labels, form, facilityId }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const canSeeTeams = isAllowed(account, 'ViewTeams');
  const canSeePeople = isAllowed(account, 'ViewMembers');
  const kind = form.values[fields.kind];
  const personId = form.values[fields.person] ?? '';
  const { data: teams, error } = useAllTeams(canSeeTeams && kind === TEAM);
  /** The person as it was chosen here. The rules hold only the id. */
  const [chosen, setChosen] = useState<PersonItem | null>(null);
  const known = useMemberName(chosen?.id === personId || !personId ? null : personId);
  const person = chosen?.id === personId ? chosen : { id: personId, name: known ?? t('escalations.unknownTarget'), isActive: true };
  const { status: kindStatus } = form.field(fields.kind);
  const { status: personStatus } = form.field(fields.person);
  return (
    <VStack gap={2}>
      <ProblemBanner error={error} />
      <Selector
        label={labels.kind}
        value={kind || null}
        placeholder={labels.nobody}
        options={[
          ...(canSeeTeams || kind === TEAM ? [{ value: TEAM, label: t('escalations.handoverTeam') }] : []),
          ...(canSeePeople || kind === PERSON ? [{ value: PERSON, label: t('escalations.handoverPerson') }] : []),
        ]}
        onChange={(value) => form.set(fields.kind, value ?? '')}
        hasClear
        {...(kindStatus && { status: kindStatus })}
      />
      {kind === TEAM && canSeeTeams && (
        <Selector
          {...form.field(fields.team)}
          label={labels.team}
          options={(teams ?? [])
            .filter((team) => team.isActive && (facilityId === null || team.facilityId === facilityId))
            .map(({ id, name }) => ({ value: id, label: name }))}
          isRequired
          hasSearch
        />
      )}
      {kind === PERSON && canSeePeople && (
        <PeoplePicker
          label={labels.person}
          chosen={personId ? [person] : []}
          onChange={([next]) => {
            setChosen(next ?? null);
            form.set(fields.person, next?.id ?? '');
          }}
          isSingle
          {...(facilityId && { worksIn: facilityId })}
          {...(personStatus && { status: personStatus })}
        />
      )}
    </VStack>
  );
}
