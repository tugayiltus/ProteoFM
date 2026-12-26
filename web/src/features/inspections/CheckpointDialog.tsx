import { Selector } from '@astryxdesign/core/Selector';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { AssetPicker, RecordPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { placesIn, type LocationItem } from '../locations/locations';
import { useFindTargets } from '../workOrders/useFindTargets';
import { InspectionProcedurePicker } from './InspectionProcedurePicker';
import type { CheckpointDraft } from './checkpoints';

interface Props {
  tree: LocationItem[];
  site: string;
  /** The checkpoint that is changed, or nothing for a new one. */
  edited: CheckpointDraft | null;
  /** Whether the page behind the dialog would lose something. While the dialog is open, it asks for both. */
  isPageUnsaved: boolean;
  onSave: (checkpoint: Omit<CheckpointDraft, 'id'>) => void;
  onClose: () => void;
}

/** One stop of a round: where, with which form and by whom. It is saved with the program, not alone. */
export function CheckpointDialog({ tree, site, edited, isPageUnsaved, onSave, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const { findPeople } = useFindTargets(site);
  const [asset, setAsset] = useState<Entry | null>(edited?.asset ?? null);
  const [procedure, setProcedure] = useState<Entry | null>(edited?.procedure ?? null);
  const [person, setPerson] = useState<Entry | null>(edited?.person ?? null);
  const places = placesIn(t, tree, site, edited?.place?.id ?? null);
  const form = useForm({
    initial: {
      locationId: edited?.place?.id ?? '', assetId: asset?.id ?? '', procedureId: procedure?.id ?? '', assigneeId: person?.id ?? '', hint: edited?.hint ?? '',
    },
    required: ['procedureId', 'assigneeId'],
    submit: ({ locationId, hint }) => {
      if (procedure && person) {
        const place = places.find(({ value }) => value === locationId);
        onSave({ place: place ? { id: place.value, label: place.label } : null, asset, procedure, person, hint: hint.trim() });
      }

      return Promise.resolve();
    },
  });
  const location = form.field('locationId');
  return (
    <EditDialog
      title={t(edited ? 'inspectionPrograms.changeCheckpoint' : 'inspectionPrograms.addCheckpoint')}
      error={form.error}
      isUnsaved={form.isUnsaved || isPageUnsaved}
      isSaving={form.isPending}
      saveLabel={t(edited ? 'inspectionPrograms.takeOver' : 'common.add')}
      form={formId}
      onReload={onClose}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <AssetPicker
          label={t('requests.asset')}
          placeholder={t('workOrders.noAsset')}
          site={site}
          value={asset}
          onChange={(next) => {
            setAsset(next);
            form.set('assetId', next?.id ?? '');
            if (next) {
              // The server takes the place of the asset.
              form.set('locationId', '');
            }
          }}
          status={form.field('assetId').status}
        />
        <Selector
          {...location}
          label={t('assets.location')}
          value={location.value || null}
          placeholder={t(asset ? 'workOrders.placeOfAsset' : 'assets.inSite')}
          options={places}
          onChange={(value) => form.set('locationId', value ?? '')}
          hasClear
          hasSearch
        />
        <InspectionProcedurePicker<Entry>
          value={procedure}
          onChange={(next) => {
            setProcedure(next && { id: next.id, label: next.label });
            form.set('procedureId', next?.id ?? '');
          }}
          status={form.field('procedureId').status}
        />
        <RecordPicker
          label={t('inspections.filledBy')}
          placeholder={t('workOrders.findTechnician')}
          none={t('people.none')}
          find={findPeople}
          value={person}
          onChange={(next) => {
            setPerson(next);
            form.set('assigneeId', next?.id ?? '');
          }}
          status={form.field('assigneeId').status}
          isRequired
        />
        <TextArea {...form.field('hint')} label={t('inspectionPrograms.hint')} description={t('inspectionPrograms.hintHelp')} />
      </form>
    </EditDialog>
  );
}
