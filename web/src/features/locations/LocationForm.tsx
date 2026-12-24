import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useRefresh, type LocationKind } from './locations';

export interface LocationValues { kind: LocationKind; parentId: string | null; code: string; name: string; timeZone: string | null }

interface Props {
  initial: LocationValues;
  /** The kinds to choose from. An existing location keeps its kind. */
  kinds?: readonly LocationKind[];
  /** The places where it can be. A new location is added below a given one, and a site is below nothing. */
  parents?: { value: string; label: string }[];
  onSave: (values: LocationValues) => Promise<unknown>;
}

const FIXED: readonly LocationKind[] = [];

/** The inputs of a new or an existing location. */
export function LocationForm({ initial, kinds = FIXED, parents, onSave }: Props) {
  const { t } = useTranslation();
  const refresh = useRefresh();
  const isSite = initial.kind === 'Facility';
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
  const reload = <Button label={t('common.reload')} onClick={() => void refresh()} />;
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        <ProblemBanner error={form.error} endContent={isConflict(form.error) ? reload : undefined} />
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
            <Selector {...form.field('timeZone')} label={t('locations.timeZone')} options={Intl.supportedValuesOf('timeZone')} hasSearch />
          )}
          <HStack><Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} /></HStack>
        </SettingsGroup>
      </VStack>
    </form>
  );
}
