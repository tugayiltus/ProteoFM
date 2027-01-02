import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { timeZonesWith } from '../../shell/timeZones';
import { useForm } from '../../shell/useForm';
import type { LocationKind } from './locations';

export interface LocationValues { kind: LocationKind; parentId: string | null; code: string; name: string; timeZone: string | null }

interface Props {
  initial: LocationValues;
  /** The kinds to choose from. An existing location keeps its kind. */
  kinds?: readonly LocationKind[];
  /** The places where it can be. A new location is added below a given one, and a site is below nothing. */
  parents?: { value: string; label: string }[];
  /** Whether the values of the form were saved a moment ago. */
  isSaved?: boolean;
  onSave: (values: LocationValues) => Promise<unknown>;
  /** Closes the inputs where they stand on a page of their record. */
  onCancel?: () => void;
  /** Starts again from the current state after another person has changed the location. */
  onReload?: () => Promise<unknown>;
}

const FIXED: readonly LocationKind[] = [];

/** The inputs of a new or an existing location. */
export function LocationForm({ initial, kinds = FIXED, parents, isSaved = false, onSave, onCancel, onReload }: Props) {
  const { t } = useTranslation();
  const isSite = initial.kind === 'Facility';
  const [isAsked, setIsAsked] = useState(false);
  const form = useForm({
    initial: { kind: initial.kind, parentId: initial.parentId ?? '', code: initial.code, name: initial.name, timeZone: initial.timeZone ?? '' },
    required: isSite ? ['name', 'code', 'timeZone'] : ['name', 'code'],
    submit: (values) => onSave({
      kind: kinds.find((kind) => kind === values.kind) ?? initial.kind,
      parentId: values.parentId || null,
      code: values.code.trim(),
      name: values.name.trim(),
      timeZone: values.timeZone || null,
    }),
  });
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        {isSaved && !form.isUnsaved && !form.isPending && <Done text={t('common.saved')} />}
        <ProblemBanner
          error={form.error}
          endContent={onReload && isConflict(form.error)
            ? <ConfirmButton label={t('common.reload')} question={t('unsaved.text')} onConfirm={onReload} />
            : undefined}
        />
        <SettingsGroup title={t('locations.details')} help={t('locations.detailsHelp')}>
          {kinds.length > 1 && (
            <Selector
              {...form.field('kind')}
              label={t('locations.kind')}
              options={kinds.map((kind) => ({ value: kind, label: t(`locations.${kind}`) }))}
            />
          )}
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <TextInput {...form.field('code')} label={t('locations.code')} hasAutoCorrect={false} />
          {parents && <Selector {...form.field('parentId')} label={t('locations.parent')} options={parents} hasSearch />}
          {isSite && (
            <Selector {...form.field('timeZone')} label={t('locations.timeZone')} options={timeZonesWith(initial.timeZone)} hasSearch />
          )}
          <HStack gap={2} wrap="wrap">
            <Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} />
            {onCancel && (
              <Button label={t('common.cancel')} isDisabled={form.isPending} onClick={form.isUnsaved ? () => setIsAsked(true) : onCancel} />
            )}
          </HStack>
        </SettingsGroup>
      </VStack>
      {onCancel && (
        <AlertDialog
          isOpen={isAsked}
          onOpenChange={() => setIsAsked(false)}
          title={t('unsaved.closeTitle')}
          description={t('unsaved.closeText')}
          actionLabel={t('unsaved.close')}
          cancelLabel={t('unsaved.keepEditing')}
          onAction={onCancel}
        />
      )}
    </form>
  );
}
