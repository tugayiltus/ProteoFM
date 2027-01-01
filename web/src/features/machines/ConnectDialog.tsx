import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { useDeviceChanges } from './machines';

/** Says which asset a machine of an outside system is. */
export function ConnectDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const account = useSignedIn();
  const { data: tree, error: treeError } = useLocationTree();
  const { connect, refresh } = useDeviceChanges();
  const [asset, setAsset] = useState<Entry | null>(null);
  const form = useForm({
    initial: { facilityId: '', assetId: '', sourceSystem: '', key: '' },
    required: ['facilityId', 'assetId', 'sourceSystem', 'key'],
    submit: async ({ assetId, sourceSystem, key }) => {
      await connect({ assetId, sourceSystem: sourceSystem.trim(), key: key.trim() });
      onClose();
    },
  });
  const site = form.values.facilityId;
  const sites = (tree ?? []).filter((item) => item.kind === 'Facility' && item.isActive && isAllowedIn(account, 'ManageWorkOrders', item.id));
  const chooseAsset = (next: Entry | null) => {
    setAsset(next);
    form.set('assetId', next?.id ?? '');
  };
  return (
    <EditDialog
      title={t('machines.connect')}
      error={form.error ?? treeError}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('machines.connect')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('machines.connectHelp')}</Text>
          <Selector
            {...form.field('facilityId')}
            label={t('members.site')}
            placeholder={t('common.choose')}
            options={sites.map((item) => namedOption(t, item))}
            isLoading={!tree && !treeError}
            onChange={(value) => {
              form.set('facilityId', value);
              // The asset belongs to the site.
              chooseAsset(null);
            }}
            hasSearch
          />
          {site && (
            <AssetPicker
              key={site}
              site={site}
              label={t('requests.asset')}
              placeholder={t('common.choose')}
              value={asset}
              onChange={chooseAsset}
              status={form.field('assetId').status}
            />
          )}
          <TextInput {...form.field('sourceSystem')} label={t('machines.system')} description={t('machines.systemHelp')} />
          <TextInput {...form.field('key')} label={t('machines.key')} description={t('machines.keyHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
