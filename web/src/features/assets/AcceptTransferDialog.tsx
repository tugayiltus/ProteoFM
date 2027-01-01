import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { placesIn, useLocationTree } from '../locations/locations';
import { VendorDialog } from '../vendors/VendorDialog';
import { StaysBehind } from './StaysBehind';
import { oneOf, useRefreshAssets } from './assets';
import { SERIAL_CHOICES, SERIAL_CLASH, useTransferSteps, type AssetTransferItem } from './transfers';

/** Accepts a move for one site. The new site also gives the place. */
export function AcceptTransferDialog({ transfer, isNewSite, onClose }: {
  transfer: AssetTransferItem; isNewSite: boolean; onClose: () => void;
}) {
  const { t } = useTranslation();
  const refresh = useRefreshAssets();
  const { accept } = useTransferSteps();
  const { data: tree = [], error: treeError } = useLocationTree();
  // Only the server sees every asset of the new site, so it tells when a decision about the number is needed.
  const [hasClash, setHasClash] = useState(false);
  const facilityId = isNewSite ? transfer.toFacilityId : transfer.fromFacilityId;
  const form = useForm({
    initial: { toLocationId: '', serialChoice: '', newSerialNumber: '' },
    required: ({ serialChoice }) => [
      ...(hasClash ? ['serialChoice' as const] : []), ...(hasClash && serialChoice === 'Replace' ? ['newSerialNumber' as const] : []),
    ],
    submit: async ({ toLocationId, serialChoice, newSerialNumber }) => {
      const choice = hasClash ? oneOf(SERIAL_CHOICES, serialChoice) : null;
      try {
        await accept(transfer.id, {
          facilityId,
          version: transfer.version,
          ...(isNewSite && toLocationId && { toLocationId }),
          ...(choice && { serialChoice: choice }),
          ...(choice === 'Replace' && { newSerialNumber: newSerialNumber.trim() }),
        });
      } catch (error) {
        if (error instanceof ApiError && error.code === SERIAL_CLASH) {
          setHasClash(true);
        }

        throw error;
      }

      onClose();
    },
  });
  const site = isNewSite ? transfer.toFacilityName : transfer.fromFacilityName;
  const isLast = (isNewSite ? transfer.fromAcceptedAt : transfer.toAcceptedAt) !== null;
  const place = form.field('toLocationId');
  return (
    <VendorDialog
      title={t('transfers.acceptFor', { site })}
      subtitle={transfer.assetName}
      saveLabel={t('transfers.accept')}
      form={form}
      refresh={refresh}
      onClose={onClose}
    >
      <Text>{t(isLast ? 'transfers.movesNow' : 'transfers.waitsFor', { site: isNewSite ? transfer.fromFacilityName : transfer.toFacilityName })}</Text>
      <StaysBehind site={transfer.fromFacilityName} openWork={transfer.openWork} />
      {isNewSite && <ProblemBanner error={treeError} />}
      {isNewSite && (
        <Selector
          {...place}
          label={t('assets.location')}
          value={place.value || null}
          placeholder={t('assets.inSite')}
          options={placesIn(t, tree, transfer.toFacilityId, null)}
          onChange={(value) => form.set('toLocationId', value ?? '')}
          hasClear
          hasSearch
        />
      )}
      {hasClash && (
        <Selector
          {...form.field('serialChoice')}
          label={t('transfers.serial', { number: transfer.serialNumber ?? '' })}
          description={t('transfers.serialHelp')}
          placeholder={t('common.choose')}
          options={SERIAL_CHOICES.map((value) => ({ value, label: t(`transfers.serialChoices.${value}`) }))}
        />
      )}
      {hasClash && form.values.serialChoice === 'Replace' && (
        <TextInput {...form.field('newSerialNumber')} label={t('transfers.newSerial')} />
      )}
    </VendorDialog>
  );
}
