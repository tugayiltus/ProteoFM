import { Button } from '@astryxdesign/core/Button';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { MemberList } from './MemberList';
import { RolesDialog } from './RolesDialog';
import type { MemberItem } from './members';

/** Which role a person has in which site. */
export default function RolesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: locations } = useLocationTree();
  const [editing, setEditing] = useState<MemberItem | null>(null);
  const canAssign = isAllowedSomewhere(account, 'AssignRoles') && locations !== undefined;
  return (
    <Page title={t('members.rolesTitle')}>
      <Text>{t('members.explain')}</Text>
      <MemberList
        label={t('members.rolesTitle')}
        renderActions={(member) => canAssign && <Button label={t('members.change')} variant="ghost" onClick={() => setEditing(member)} />}
      />
      {editing && locations && <RolesDialog key={editing.id} member={editing} locations={locations} onClose={() => setEditing(null)} />}
    </Page>
  );
}
