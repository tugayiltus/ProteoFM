import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { namedOption } from '../../shell/samples';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetPicker } from '../assets/RecordPicker';
import { assetAddress, type Entry } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { PartName } from './PartName';
import { PartPicker, StockDialog } from './StockFields';
import { useStockChanges, type PartDetails, type PartEntry } from './parts';
import { useAmounts } from './useAmounts';

function EquivalentDialog({ partId, onClose }: { partId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const { addEquivalent } = useStockChanges();
  const [part, setPart] = useState<PartEntry | null>(null);
  const form = useForm({
    initial: { equivalentId: '', reason: '' },
    required: ['equivalentId', 'reason'],
    submit: async ({ equivalentId, reason }) => {
      await addEquivalent(partId, { equivalentId, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <StockDialog title={t('parts.addEquivalent')} saveLabel={t('common.add')} form={form} onClose={onClose}>
      <PartPicker
        value={part}
        onChange={(next) => {
          setPart(next);
          form.set('equivalentId', next?.id ?? '');
        }}
        status={form.field('equivalentId').status}
        exceptId={partId}
      />
      <TextArea {...form.field('reason')} label={t('approvals.reason')} description={t('parts.equivalentReasonHelp')} />
    </StockDialog>
  );
}

function AssetDialog({ partId, onClose }: { partId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const { addAsset } = useStockChanges();
  const { data: tree, error } = useLocationTree();
  const [asset, setAsset] = useState<Entry | null>(null);
  const form = useForm({
    initial: { site: '', assetId: '' },
    required: ['site', 'assetId'],
    submit: async ({ assetId }) => {
      await addAsset(partId, { assetId });
      onClose();
    },
  });
  const { site } = form.values;
  return (
    <StockDialog title={t('parts.addAsset')} saveLabel={t('common.add')} form={form} onClose={onClose}>
      <ProblemBanner error={error} />
      <Selector
        {...form.field('site')}
        label={t('members.site')}
        placeholder={t('common.choose')}
        options={(tree ?? []).filter(({ kind, isActive }) => kind === 'Facility' && isActive).map((item) => namedOption(t, item))}
        onChange={(value) => {
          form.set('site', value);
          form.set('assetId', '');
          setAsset(null);
        }}
        hasSearch
      />
      {site && (
        <AssetPicker
          label={t('requests.asset')}
          placeholder={t('common.choose')}
          site={site}
          value={asset}
          onChange={(next) => {
            setAsset(next);
            form.set('assetId', next?.id ?? '');
          }}
          status={form.field('assetId').status}
        />
      )}
    </StockDialog>
  );
}

/** The parts that can stand in for this one, and the assets that take it. */
export function PartLinks({ details: { part, equivalents, assets }, canManage }: { details: PartDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { amount } = useAmounts();
  const { removeEquivalent, removeAsset } = useStockChanges();
  const [open, setOpen] = useState<'equivalent' | 'asset' | null>(null);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  const canOpenAssets = isAllowedSomewhere(account, 'ViewAssets');
  return (
    <>
      <SettingsGroup title={t('parts.equivalents')} help={t('parts.equivalentsHelp')}>
        {equivalents.length === 0 && <Text color="secondary">{t('parts.noEquivalents')}</Text>}
        {equivalents.length > 0 && (
          <List hasDividers aria-label={t('parts.equivalents')}>
            {equivalents.map(({ id, sku, name, reason, available }) => (
              <ListItem
                key={id}
                label={<PartName id={id} sku={sku} name={name} />}
                description={(
                  <VStack gap={1}>
                    <Text>{`${t('stock.available')}: ${amount(available, part.unit)}`}</Text>
                    <Text>{`${t('approvals.reason')}: ${reason}`}</Text>
                    {canManage && (
                      <HStack>
                        <ConfirmButton
                          label={t('parts.removeOne', { name: sku })}
                          question={t('parts.removeEquivalentHelp')}
                          onConfirm={() => removeEquivalent(part.id, id)}
                          isRepeatable
                        />
                      </HStack>
                    )}
                  </VStack>
                )}
              />
            ))}
          </List>
        )}
        {canManage && <HStack><Button label={t('parts.addEquivalent')} onClick={() => setOpen('equivalent')} /></HStack>}
      </SettingsGroup>
      <SettingsGroup title={t('parts.assets')} help={t('parts.assetsHelp')}>
        {assets.length === 0 && <Text color="secondary">{t('parts.noAssets')}</Text>}
        {assets.length > 0 && (
          <List hasDividers aria-label={t('parts.assets')}>
            {assets.map(({ id, code, name }) => (
              <ListItem
                key={id}
                label={canOpenAssets ? <Link href={assetAddress(id)}>{`${code} · ${name}`}</Link> : `${code} · ${name}`}
                description={canManage && (
                  // The link right above needs some room, so that a finger does not hit the button instead.
                  <VStack paddingBlockStart={1}>
                    <HStack>
                      <ConfirmButton
                        label={t('parts.removeOne', { name: code })}
                        question={t('parts.removeAssetHelp')}
                        onConfirm={() => removeAsset(part.id, id)}
                        isRepeatable
                      />
                    </HStack>
                  </VStack>
                )}
              />
            ))}
          </List>
        )}
        {canManage && <HStack><Button label={t('parts.addAsset')} onClick={() => setOpen('asset')} /></HStack>}
      </SettingsGroup>
      {open === 'equivalent' && <EquivalentDialog partId={part.id} onClose={close} />}
      {open === 'asset' && <AssetDialog partId={part.id} onClose={close} />}
    </>
  );
}
