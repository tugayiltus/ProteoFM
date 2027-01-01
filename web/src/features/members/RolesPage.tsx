import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { MemberList } from './MemberList';
import { OwnRolesDialog } from './OwnRolesDialog';
import { RolesDialog } from './RolesDialog';
import type { MemberItem } from './members';

/** Which role a person has in which site. */
export default function RolesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data: locations } = useLocationTree();
  const [editing, setEditing] = useState<MemberItem | null>(null);
  const [editingOwn, setEditingOwn] = useState<MemberItem | null>(null);
  const canAssign = isAllowedSomewhere(account, 'AssignRoles') && locations !== undefined;
  return (
    <Page title={t('members.rolesTitle')}>
      <Text>{t('members.explain')}</Text>
      <MemberList
        label={t('members.rolesTitle')}
        renderActions={(member) => canAssign && (
          <HStack gap={1} wrap="wrap">
            <Button label={t('common.actionFor', { action: t('members.change'), name: member.displayName })} variant="ghost" onClick={() => setEditing(member)}>
              {t('members.change')}
            </Button>
            <Button label={t('members.ownRolesFor', { name: member.displayName })} variant="ghost" onClick={() => setEditingOwn(member)}>
              {t('members.ownRoles')}
            </Button>
          </HStack>
        )}
      />
      {editing && locations && <RolesDialog key={editing.id} member={editing} locations={locations} onClose={() => setEditing(null)} />}
      {editingOwn && locations && <OwnRolesDialog key={editingOwn.id} member={editingOwn} locations={locations} onClose={() => setEditingOwn(null)} />}
    </Page>
  );
}
