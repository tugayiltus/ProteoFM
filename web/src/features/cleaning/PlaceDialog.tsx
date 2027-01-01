import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { RecordPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { ProcedurePicker } from '../procedures/ProcedurePicker';
import { useFindTargets } from '../workOrders/useFindTargets';
import type { PlaceDraft, PlaceTexts } from './places';

interface Props {
  texts: PlaceTexts;
  site: string;
  /** The places that can be chosen, and the one that is changed. */
  places: { value: string; label: string }[];
  /** The place that is changed, or nothing for a new one. */
  edited: PlaceDraft | null;
  /** Whether the page behind the dialog would lose something. While the dialog is open, it asks for both. */
  isPageUnsaved: boolean;
  onSave: (place: Omit<PlaceDraft, 'id'>) => void;
  onClose: () => void;
}

/** One place of a round: where, with which form and by whom. It is saved with the program, not alone. */
export function PlaceDialog({ texts, site, places, edited, isPageUnsaved, onSave, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const { findPeople } = useFindTargets(site);
  const [procedure, setProcedure] = useState<Entry | null>(edited?.procedure ?? null);
  const [person, setPerson] = useState<Entry | null>(edited?.person ?? null);
  const start = places.find(({ value }) => value === edited?.place.id)?.value ?? '';
  const form = useForm({
    initial: { locationId: start, procedureId: procedure?.id ?? '', assigneeId: person?.id ?? '', hint: edited?.hint ?? '' },
    required: ['locationId', 'procedureId', 'assigneeId'],
    submit: ({ locationId, hint }) => {
      const place = places.find(({ value }) => value === locationId);
      if (place && procedure && person) {
        onSave({ place: { id: place.value, label: place.label }, procedure, person, hint: hint.trim() });
      }

      return Promise.resolve();
    },
  });
  return (
    <EditDialog
      title={t(edited ? 'cleaningPrograms.changePlace' : 'cleaningPrograms.addPlace')}
      error={form.error}
      isUnsaved={form.isUnsaved || isPageUnsaved}
      isSaving={form.isPending}
      saveLabel={t(edited ? 'cleaningPrograms.takeOver' : 'common.add')}
      form={formId}
      onReload={onClose}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector {...form.field('locationId')} label={t('assets.location')} placeholder={t('common.choose')} options={places} hasSearch />
          <ProcedurePicker<Entry>
            value={procedure}
            onChange={(next) => {
              setProcedure(next && { id: next.id, label: next.label });
              form.set('procedureId', next?.id ?? '');
            }}
            status={form.field('procedureId').status}
            isRequired
          />
          <RecordPicker
            label={t(texts.person)}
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
          <TextArea {...form.field('hint')} label={t('cleaningPrograms.hint')} description={t('cleaningPrograms.hintHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
