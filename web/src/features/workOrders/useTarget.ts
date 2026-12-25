import { useState } from 'react';
import type { Form } from '../../shell/useForm';
import type { Entry } from '../assets/assets';
import type { PersonItem } from '../members/PeoplePicker';
import type { TargetName } from './workOrders';

/** Who shall do the work. The choice lives here, so that it stays when the fields are hidden for a while. */
export function useTarget(set: Form<TargetName>['set']) {
  const [person, setPerson] = useState<PersonItem | null>(null);
  const [team, setTeam] = useState<Entry | null>(null);
  const [department, setDepartment] = useState<Entry | null>(null);
  const choosePerson = (next: PersonItem | null) => {
    setPerson(next);
    set('assigneeId', next?.id ?? '');
  };
  // Work waits with a team or with a department, never with both.
  const chooseQueue = (nextTeam: Entry | null, nextDepartment: Entry | null) => {
    setTeam(nextTeam);
    setDepartment(nextDepartment);
    set('teamId', nextTeam?.id ?? '');
    set('departmentId', nextDepartment?.id ?? '');
  };
  return {
    person,
    team,
    department,
    choosePerson,
    chooseTeam: (next: Entry | null) => chooseQueue(next, next ? null : department),
    chooseDepartment: (next: Entry | null) => chooseQueue(next ? null : team, next),
    clear: () => {
      choosePerson(null);
      chooseQueue(null, null);
    },
  };
}
