import { Button } from '@astryxdesign/core/Button';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { canWriteProcedures } from '../procedures/procedures';
import { ManualDialog } from './ManualDialog';
import { ManualTable } from './labels';
import { useManuals } from './manuals';

/** The manuals of the machines, every edition with the days on which it is in force. */
export default function ManualsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const canWrite = canWriteProcedures(useSignedIn());
  const [isNew, setIsNew] = useState(false);
  const { search, state, page } = address;
  const { data, error } = useManuals({ search: useDebounced(search), isInForce: state && state === 'active', page });
  return (
    <Page
      title={t('manuals.title')}
      actions={canWrite && <Button label={t('manuals.new')} variant="primary" onClick={() => setIsNew(true)} />}
    >
      <Text type="supporting" color="secondary">{t('manuals.help')}</Text>
      <ListFrame
        address={address}
        searchLabel={t('manuals.search')}
        state={{
          label: t('locations.state'),
          any: t('manuals.anyState'),
          names: { active: t('manuals.state.inForce'), inactive: t('manuals.notInForce') },
        }}
        none={t('manuals.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <ManualTable label={t('manuals.title')} items={data?.items ?? []} />
      </ListFrame>
      {isNew && <ManualDialog onClose={() => setIsNew(false)} />}
    </Page>
  );
}
