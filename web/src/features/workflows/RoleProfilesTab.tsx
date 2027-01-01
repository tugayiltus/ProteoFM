import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RoleProfileDialog } from './RoleProfileDialog';
import { useRoleProfiles, type RoleProfile } from './workflows';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const PERMISSIONS_WIDTH = 280;
const ACTIONS_WIDTH = 120;

type Row = RoleProfile & Record<string, unknown>;
type Open = { source: RoleProfile | null } | null;

/** The own roles of the organization. They are given to members on the page for roles. */
export function RoleProfilesTab() {
  const { t, i18n } = useTranslation();
  const { data, error } = useRoleProfiles();
  const [open, setOpen] = useState<Open>(null);
  return (
    <>
      <Text type="supporting">{t('workflows.roles.help')}</Text>
      <HStack gap={3} vAlign="center" wrap="wrap">
        <Button label={t('workflows.roles.add')} variant="primary" isDisabled={!data} onClick={() => setOpen({ source: null })} />
        <Link href="/admin/roles">{t('workflows.roles.toMembers')}</Link>
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <EmptyState title={t('workflows.roles.none')} description={t('workflows.roles.noneHelp')} headingLevel={2} />}
      {data && data.items.length > 0 && (
        <RecordTable<Row>
          aria-label={t('workflows.tab.roles')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'name', header: t('workflows.roles.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ name, isActive, members }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  <Text color="secondary">{t('workflows.roles.members', { count: members })}</Text>
                  {!isActive && <HStack><Badge label={t('workflows.roles.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'permissions', header: t('workflows.roles.permissions'), width: proportional(3, { minWidth: PERMISSIONS_WIDTH }),
              renderCell: ({ permissions }) => (
                <Text>{new Intl.ListFormat(i18n.language, { type: 'unit' }).format(permissions.map((one) => t(`workflows.roles.permission.${one}`)))}</Text>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => (
                <Button label={t('departments.editTitle', { name: item.name })} variant="ghost" onClick={() => setOpen({ source: item })}>
                  {t('departments.edit')}
                </Button>
              ),
            },
          ]}
        />
      )}
      {open && data && <RoleProfileDialog source={open.source} offered={data.offered} onClose={() => setOpen(null)} />}
    </>
  );
}
