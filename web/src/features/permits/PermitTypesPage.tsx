import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { HStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { PermitTypeDialog } from './PermitTypeDialog';
import { permitTypeAddress, usePermitTypes, type PermitTypeItem } from './permitTypes';
import { permitTypeName } from './permits';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 150;

/** The kinds of work permits: the given ones, and those that the organization adds. */
export default function PermitTypesPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const address = useAddressFilter();
  const { data, error } = usePermitTypes(address.state, address.page);
  const [isAdding, setIsAdding] = useState(false);
  return (
    <Page title={t('permitTypes.title')} actions={<Button label={t('permitTypes.add')} variant="primary" onClick={() => setIsAdding(true)} />}>
      <Text color="secondary">{t('permitTypes.help')}</Text>
      <ListFrame
        address={address}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('teams.active'), inactive: t('teams.inactive') } }}
        none={t('permitTypes.none')}
        error={error}
        data={data}
      >
        <RecordTable<PermitTypeItem & Record<string, unknown>>
          aria-label={t('permitTypes.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'name', header: t('permits.type'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: (type) => <Link href={permitTypeAddress(type.id)}>{permitTypeName(t, type)}</Link>,
            },
            {
              key: 'publishedNumber', header: t('permits.version'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ publishedNumber }) => <Text>{publishedNumber ?? t('permitTypes.unpublished')}</Text>,
            },
            {
              key: 'isActive', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ isActive }) => (
                <HStack><Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'teams.active' : 'teams.inactive')} /></HStack>
              ),
            },
          ]}
        />
      </ListFrame>
      {isAdding && (
        <PermitTypeDialog
          onSaved={(id) => {
            setIsAdding(false);
            if (id) {
              void navigate(permitTypeAddress(id));
            }
          }}
          onClose={() => setIsAdding(false)}
        />
      )}
    </Page>
  );
}
