import { expect, test } from 'vitest';
import { ROLES } from './members';
import { choiceOf, grantsOf } from './roleChoice';

test('no role is lost when the roles of a person are opened and saved', () => {
  const grants = ROLES.map((role) => ({ role, facilityId: role === 'OrgAdmin' ? null : 'site' }));

  expect(grantsOf(choiceOf(grants))).toEqual(grants);
});
